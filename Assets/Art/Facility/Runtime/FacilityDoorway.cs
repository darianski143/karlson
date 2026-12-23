using UnityEngine;

namespace Jimmy.Facility
{
    // Deprecated (kit v0): replaced by FacilityDoor on the "Door" child of Doorframe_Modular.
    // Kept only so scenes/prefabs saved with the first kit version do not show a missing script;
    // the kit builder no longer adds it. Safe to delete once every Doorframe_Modular is rebuilt.
    [AddComponentMenu("")]
    [DisallowMultipleComponent]
    public sealed class FacilityDoorway : MonoBehaviour
    {
        public Vector2 opening = new Vector2(2.4f, 3f);
        public GameObject lockdownDoor;

        public bool IsClosed => lockdownDoor != null && lockdownDoor.activeSelf;

        public void SetClosed(bool closed)
        {
            if (lockdownDoor != null) lockdownDoor.SetActive(closed);
        }
    }
}
