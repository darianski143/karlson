using System;
using System.Collections.Generic;
using Jimmy.Movement;
using UnityEngine;
namespace Jimmy.Combat
{
    public enum KillStyle { Base, Slide, Air, Wallrun, GunThrow }
    public readonly struct StyleAward
    {
        public readonly KillStyle Style;
        public readonly int Points;
        public readonly float Multiplier, Time;
        public StyleAward(KillStyle style, int points, float multiplier, float time)
        { Style = style; Points = points; Multiplier = multiplier; Time = time; }
        public string Label => Style == KillStyle.GunThrow ? "GUN THROW KILL" :
            Style == KillStyle.Wallrun ? "WALLRUN KILL" : Style == KillStyle.Slide ? "SLIDE KILL" :
            Style == KillStyle.Air ? "AIR KILL" : "BASE KILL";
    }
    public sealed class CombatScoreDirector : MonoBehaviour
    {
        public CombatTuning settings;
        public int Total { get; private set; }
        public int Streak { get; private set; }
        public float Multiplier => settings != null && Time.unscaledTime - lastKill < settings.comboWindow
            ? Mathf.Min(settings.maximumCombo, 1 + Mathf.Max(0, Streak - 1) * settings.comboStep) : 1;
        public event Action<StyleAward> Scored;
        public bool ExternalHud { get; set; }
        public IReadOnlyList<StyleAward> Feed => feed;
        private readonly List<StyleAward> feed = new List<StyleAward>();
        private float lastKill = float.NegativeInfinity;
        public static KillStyle Classify(DamageCause cause, MovementState movement, bool grounded)
        {
            if (cause == DamageCause.GunThrow) return KillStyle.GunThrow;
            if (movement == MovementState.WallRunningLeft || movement == MovementState.WallRunningRight) return KillStyle.Wallrun;
            if (movement == MovementState.Sliding) return KillStyle.Slide;
            return grounded ? KillStyle.Base : KillStyle.Air;
        }
        public StyleAward Award(KillStyle style, float now)
        {
            if (settings == null || float.IsNaN(now) || float.IsInfinity(now)) return default;
            Streak = now >= lastKill && now - lastKill < settings.comboWindow ? Streak + 1 : 1;
            lastKill = now;
            int basis = style == KillStyle.GunThrow ? settings.throwKillPoints : style == KillStyle.Wallrun ? settings.wallrunKillPoints :
                style == KillStyle.Slide ? settings.slideKillPoints : style == KillStyle.Air ? settings.airKillPoints : settings.baseKillPoints;
            float multiplier = Mathf.Min(settings.maximumCombo, 1 + (Streak - 1) * settings.comboStep);
            var award = new StyleAward(style, Mathf.RoundToInt(basis * multiplier), multiplier, now);
            Total += award.Points;
            feed.Insert(0, award);
            while (feed.Count > Mathf.Max(1, settings.maximumFeedEntries)) feed.RemoveAt(feed.Count - 1);
            Scored?.Invoke(award);
            return award;
        }
        public void ResetScore() { Total = Streak = 0; lastKill = float.NegativeInfinity; feed.Clear(); }
        internal static void EnemyKilled(CombatHealth victim, DamageHit hit)
        {
            if ((victim.GetComponent<CombatEnemy>() == null && victim.GetComponent<WillyBossController>() == null) || hit.Source == null) return;
            var player = hit.Source.GetComponentInParent<PlayerCombat>();
            if (player == null || player.gameObject == victim.gameObject) return;
            player.Initialize();
            var score = player.GetComponent<CombatScoreDirector>();
            var motor = player.GetComponent<RigidbodyMotor>();
            if (score != null && motor != null)
                score.Award(Classify(hit.Cause, motor.State, motor.IsGrounded), Time.unscaledTime);
        }
        public void DrawHud()
        {
            if (settings == null) return;
            var original = GUI.color;
            float x = Mathf.Max(12, Screen.width - 330);
            GUI.Label(new Rect(x, 115, 320, 24), $"STYLE {Total}   x{Multiplier:0.0}");
            for (int i = 0; i < feed.Count; i++)
            {
                var entry = feed[i]; float age = Time.unscaledTime - entry.Time;
                if (age >= settings.feedDuration) continue;
                GUI.color = new Color(1, 0.85f, 0.25f, 1 - age / Mathf.Max(0.01f, settings.feedDuration));
                GUI.Label(new Rect(x, 145 + i * 26 - age * settings.feedRiseSpeed, 320, 26),
                    $"{entry.Label} +{entry.Points}" + (entry.Multiplier > 1 ? $"  x{entry.Multiplier:0.0}" : ""));
            }
            GUI.color = original;
        }
        private void OnGUI() { if (!ExternalHud) DrawHud(); }
    }
}
