using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace Colony
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class SectorTeleport : UdonSharpBehaviour
    {
        public float radius;
        public Transform structurePivot;
        public Transform spokePivot;
        public Transform buildingPivot;
        public Transform lightPivot;
        private Quaternion lightBaseRotation;
        private bool lightBaseCaptured;
        [HideInInspector] public int logicalSector;
        private float readyAt;

        private void Update()
        {
            VRCPlayerApi player = Networking.LocalPlayer;
            if (!Utilities.IsValid(player)) return;

            Vector3 p = player.GetPosition();
            float now = Time.time;
            int direction = SectorMath.Crossing(SectorMath.Angle(p.x, p.y, radius), now, readyAt);
            if (direction == 0) return;

            Vector3 v = player.GetVelocity();
            Quaternion q = player.GetRotation();
            SectorMath.Rotate(p.x, p.y, radius, direction, out float px, out float py);
            SectorMath.Rotate(v.x, v.y, 0f, direction, out float vx, out float vy);
            SectorMath.RotateOrientation(q.x, q.y, q.z, q.w, direction,
                out float qx, out float qy, out float qz, out float qw);

            readyAt = now + SectorMath.CooldownSeconds;
            player.TeleportTo(new Vector3(px, py, p.z), new Quaternion(qx, qy, qz, qw),
                VRC_SceneDescriptor.SpawnOrientation.Default, false);
            player.SetVelocity(new Vector3(vx, vy, v.z));
            logicalSector = SectorMath.Advance(logicalSector, direction);
            // Absolute angle avoids accumulating drift over successive laps.
            // Axial structures rotate with the player to preserve their relative pose;
            // spokes rotate the other way so none enters the walkable sector.
            structurePivot.rotation = Quaternion.AngleAxis(-logicalSector * SectorMath.Step, Vector3.forward);
            if (spokePivot) spokePivot.rotation = Quaternion.AngleAxis(logicalSector * SectorMath.Step, Vector3.forward);
            if (buildingPivot) buildingPivot.rotation = Quaternion.AngleAxis(-logicalSector * SectorMath.Step, Vector3.forward);
            if (lightPivot)
            {
                if (!lightBaseCaptured) { lightBaseRotation = lightPivot.rotation; lightBaseCaptured = true; }
                lightPivot.rotation = Quaternion.AngleAxis(-logicalSector * SectorMath.Step, Vector3.forward) * lightBaseRotation;
            }
        }
    }
}
