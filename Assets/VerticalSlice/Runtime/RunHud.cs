using Jimmy.Combat;
using System;
using UnityEngine;

namespace Jimmy.Run
{
    public sealed class RunHud : MonoBehaviour
    {
        public GameFlow flow;
        private GUIStyle title, body;
        private CombatScoreDirector score;
        private float scorePulseUntil;
        private Component scoreOwner;
        private bool scoreMissing;
        private void Update()
        {
            var owner = flow != null ? flow.player : null;
            if (owner == scoreOwner && (owner == null || score != null || scoreMissing)) return;   // no GetComponent per frame
            scoreOwner = owner;
            var current = owner != null ? owner.GetComponent<CombatScoreDirector>() : null;
            scoreMissing = owner != null && current == null;
            if (current == score) return;
            UnbindScore(); score = current;
            if (score != null) { score.ExternalHud = true; score.Scored += OnScored; }
        }
        private void OnScored(StyleAward award) => scorePulseUntil = award.Time + 0.2f;
        private void UnbindScore()
        {
            if (score != null) { score.Scored -= OnScored; score.ExternalHud = false; }
            score = null;
        }
        private void OnDisable() { UnbindScore(); scoreOwner = null; scoreMissing = false; }
        public static string FormatTime(double seconds)
        {
            long milliseconds = (long)System.Math.Round(System.Math.Max(0, seconds) * 1000);
            return $"{milliseconds / 60000:00}:{milliseconds / 1000 % 60:00}.{milliseconds % 1000:000}";
        }
        private int cachedFrame = -1, cachedAmmo = -1, cachedHp = -1, cachedMs = -1;
        private bool cachedCore;
        private WeaponDefinition cachedWeapon;
        private double? cachedBestValue = double.NaN;
        private string cachedTitle = "", cachedStatus = "", cachedHelp = "", cachedBest = "--";
        private CombatHealth playerHealth;
        private PlayerCombat playerCombat;
        private Component boundPlayer;
        private void RefreshText()
        {
            cachedFrame = Time.frameCount;
            if (boundPlayer != flow.player)
            {
                boundPlayer = flow.player;
                playerHealth = boundPlayer != null ? boundPlayer.GetComponent<CombatHealth>() : null;
                playerCombat = boundPlayer != null ? boundPlayer.GetComponent<PlayerCombat>() : null;
            }
            double? bestValue = flow.BestTimes?.Best;
            if (!Nullable.Equals(bestValue, cachedBestValue))
            {
                cachedBestValue = bestValue;
                cachedBest = bestValue is double bestTime ? FormatTime(bestTime) : "--";
                cachedHelp = $"Best {cachedBest} • E: pickup • R: flip • G: throw • T / Start: restart";
            }
            int ms = (int)(System.Math.Max(0, flow.ElapsedSeconds) * 20);   // 50 ms steps
            if (ms != cachedMs) { cachedMs = ms; cachedTitle = flow.settings.levelTitle + "   " + FormatTime(flow.ElapsedSeconds); }
            var weapon = playerCombat != null ? playerCombat.Equipped : null;
            int ammo = playerCombat != null ? playerCombat.EquippedAmmo : 0;
            int hp = playerHealth != null ? Mathf.RoundToInt(playerHealth.Health) : 0;
            if (weapon != cachedWeapon || ammo != cachedAmmo || hp != cachedHp || flow.HasCore != cachedCore || cachedStatus.Length == 0)
            {
                cachedWeapon = weapon; cachedAmmo = ammo; cachedHp = hp; cachedCore = flow.HasCore;
                cachedStatus = $"{(flow.HasCore ? "CORE SECURED — EXTRACT" : "RECOVER THE RELAY CORE")}  |  {weapon?.displayName} [{ammo}]  |  HP {hp}";
            }
        }
        private void OnGUI()
        {
            if (flow == null || flow.settings == null) return;
            if (title == null)
            {
                title = new GUIStyle(GUI.skin.label) { fontSize = 24, alignment = TextAnchor.MiddleCenter };
                body = new GUIStyle(GUI.skin.label) { fontSize = 15, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            }
            float width = Mathf.Min(680, Screen.width - 24), x = (Screen.width - width) / 2;
            // Strings are rebuilt at most once per frame and the timer at 20 Hz, instead of on every OnGUI call.
            if (Time.frameCount != cachedFrame) RefreshText();
            string best = cachedBest;
            GUI.Box(new Rect(x, 12, width, 94), "");
            GUI.Label(new Rect(x, 18, width, 30), cachedTitle, title);
            GUI.Label(new Rect(x + 8, 50, width - 16, 24), cachedStatus, body);
            GUI.Label(new Rect(x, 75, width, 22), cachedHelp, body);

            if (score != null)
            {
                score.DrawHud();
                if (Time.unscaledTime < scorePulseUntil)
                    GUI.Label(new Rect(x, 104, width, 24), "STYLE BONUS", body);
            }
            if (flow.State == RunState.Running) return;
            float panelWidth = Mathf.Min(520, Screen.width - 24), panelX = (Screen.width - panelWidth) / 2, panelY = Screen.height * 0.35f;
            GUI.Box(new Rect(panelX, panelY, panelWidth, 190), "");
            string headline = flow.State == RunState.Finished ? "CORE EXTRACTED" :
                flow.State == RunState.Dead ? "RUN ENDED" : flow.State == RunState.Restarting ? "RESTARTING" : "READY";
            GUI.Label(new Rect(panelX, panelY + 15, panelWidth, 32), headline, title);
            string detail = flow.State == RunState.Finished ?
                $"{FormatTime(flow.ElapsedSeconds)}\nBest {best}{(flow.NewBest ? " — NEW BEST" : "")}" :
                flow.State == RunState.Dead ? flow.DeathReason : flow.settings.objectiveText;
            GUI.Label(new Rect(panelX + 15, panelY + 55, panelWidth - 30, 70), detail, body);
            GUI.Label(new Rect(panelX + 15, panelY + 135, panelWidth - 30, 42),
                flow.State == RunState.Dead && flow.settings.autoRestartAfterDeath ? "Restarting shortly • T / Start to retry now" : "T / Start: new run", body);
        }
    }
}
