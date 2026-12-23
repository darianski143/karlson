using System.Collections.Generic;
using Jimmy.Facility.Editor;
using UnityEngine;

namespace Jimmy.Weapons.Editor
{
    // Procedural shotgun traced from the side-view reference (1042 x 342 px, muzzle on the left):
    // black body and muzzle block, white heat shield with four cyan vents, white pump under the barrel,
    // white receiver with three dark diagonal cuts, cyan side insert, cyan dial, white trigger, black curved grip.
    // Pixel coordinates are kept so the profile can be compared 1:1 with the drawing.
    public static class ShotgunDesign
    {
        public const string Name = "Weapon_Shotgun";
        public const float Length = 0.82f;                       // muzzle face to grip heel
        private const float PxLeft = 75f, PxRight = 976f;          // traced extent of the drawing
        private static readonly float S = Length / (PxRight - PxLeft);
        private const float Cx = 525f, Cy = 170f;                  // drawing centre (re-centred again on the mesh bounds)

        // Drawing pixel -> profile (z forward, y up), metres.
        public static Vector2 Px(float x, float y) => new Vector2((Cx - x) * S, (Cy - y) * S);

        private static Vector2[] Poly(params float[] xy)
        {
            var points = new Vector2[xy.Length / 2];
            for (int i = 0; i < points.Length; i++) points[i] = Px(xy[2 * i], xy[2 * i + 1]);
            return points;
        }

        private static Vector2[] Rect(float x0, float y0, float x1, float y1) => Poly(x0, y0, x1, y0, x1, y1, x0, y1);

        private static Vector2[] Circle(float cx, float cy, float r, int segments)
        {
            var points = new Vector2[segments];
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                points[i] = Px(cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r);
            }
            return points;
        }

        public static List<WeaponPart> Parts()
        {
            const FacilitySlot white = FacilitySlot.White, dark = FacilitySlot.Dark, cyan = FacilitySlot.Cyan;
            var parts = new List<WeaponPart>
            {
                // Barrel group
                new WeaponPart("Muzzle block", Poly(75, 48, 160, 44, 176, 58, 176, 124, 152, 126, 150, 200, 100, 205, 92, 128, 75, 124), 0.026f, dark),
                new WeaponPart("Barrel", Rect(150, 58, 520, 122), 0.022f, dark),
                new WeaponPart("Heat shield", Rect(170, 50, 515, 80), 0.024f, white),
                new WeaponPart("Front nub", Rect(80, 142, 100, 172), 0.012f, white),
                new WeaponPart("Magazine tube", Poly(380, 120, 530, 120, 530, 160, 452, 172, 398, 172, 382, 160), 0.022f, dark),
                // Hidden inside the pump at rest; visible when the pump is racked back.
                new WeaponPart("Magazine tube front", Rect(168, 134, 400, 180), 0.016f, dark),
                new WeaponPart("Pump", Poly(156, 120, 405, 118, 416, 128, 416, 186, 404, 198, 382, 192, 180, 192, 162, 200, 152, 186, 152, 130), 0.032f, white),
                // Receiver group
                new WeaponPart("Receiver core", Poly(470, 100, 720, 100, 720, 186, 505, 186), 0.028f, dark),
                new WeaponPart("Upper block", Poly(470, 80, 515, 50, 605, 50, 612, 62, 612, 110, 492, 110), 0.03f, white),
                new WeaponPart("Rear body", Poly(605, 60, 708, 60, 712, 45, 736, 45, 740, 60, 785, 60, 802, 80, 802, 150,
                    780, 172, 735, 176, 720, 184, 700, 128, 605, 128), 0.03f, white),
                new WeaponPart("Lower rail", Poly(515, 160, 650, 160, 668, 182, 716, 182, 706, 192, 520, 192, 505, 175), 0.03f, white),
                new WeaponPart("Top window", Rect(612, 74, 702, 98), 0.031f, dark),
                new WeaponPart("Cut 1", Poly(522, 52, 534, 52, 564, 106, 552, 106), 0.031f, dark),
                new WeaponPart("Cut 2", Poly(540, 52, 552, 52, 582, 106, 570, 106), 0.031f, dark),
                new WeaponPart("Cut 3", Poly(558, 52, 570, 52, 600, 106, 588, 106), 0.031f, dark),
                new WeaponPart("Side insert", Poly(528, 130, 688, 130, 712, 156, 712, 182, 668, 182, 652, 158, 545, 158), 0.031f, cyan),
                new WeaponPart("Dial ring", Circle(742, 117, 21, 16), 0.0305f, dark),
                new WeaponPart("Dial", Circle(742, 117, 15, 16), 0.0315f, cyan),
                new WeaponPart("Trigger", Poly(750, 174, 764, 174, 772, 192, 780, 212, 768, 214, 758, 194), 0.008f, white),
                new WeaponPart("Grip", Poly(785, 90, 830, 78, 872, 88, 905, 122, 936, 180, 966, 228, 976, 262, 966, 290,
                    930, 296, 904, 280, 884, 236, 858, 196, 832, 168, 802, 160, 785, 150), 0.026f, dark),
            };
            // Four cyan vents in the heat shield.
            float[] vents = { 218, 270, 282, 332, 346, 396, 410, 448 };
            for (int i = 0; i < vents.Length; i += 2)
                parts.Add(new WeaponPart($"Vent {i / 2 + 1}", Rect(vents[i], 64, vents[i + 1], 76), 0.0245f, cyan));
            return parts;
        }

        // Sockets in the same (un-centred) frame as Parts(); x = side offset.
        public static Vector3 Muzzle => Socket(75f, 90f, 0f) + new Vector3(0, 0, 0.004f);
        public static Vector3 Eject => Socket(655f, 86f, 0.032f);
        public static Vector3 Grip => Socket(772f, 158f, 0f);

        private static Vector3 Socket(float x, float y, float side)
        {
            var p = Px(x, y);
            return new Vector3(side, p.y, p.x);
        }
    }
}
