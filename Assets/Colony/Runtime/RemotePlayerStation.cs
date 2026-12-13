using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace Colony
{
    // RRP: each player owns a PlayerObject with a station. The owner stays in
    // the station and syncs their logical sector; every other client moves
    // the remote copy's station to the sector-relative display position.
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class RemotePlayerStation : UdonSharpBehaviour
    {
        public float radius;
        public Transform stationTransform;
        public SectorTeleport sectorTeleport;

        [UdonSynced] public int syncedSector;

        private VRCPlayerApi owner;
        private bool inStation;

        private void Start()
        {
            owner = Networking.GetOwner(gameObject);
        }

        public override void OnStationEntered(VRCPlayerApi player)
        {
            if (Utilities.IsValid(owner) && player.playerId == owner.playerId) inStation = true;
        }

        public override void OnStationExited(VRCPlayerApi player)
        {
            if (Utilities.IsValid(owner) && player.playerId == owner.playerId) inStation = false;
        }

        private void Update()
        {
            VRCPlayerApi local = Networking.LocalPlayer;
            if (!Utilities.IsValid(local)) return;
            if (!Utilities.IsValid(owner)) owner = Networking.GetOwner(gameObject);
            if (!Utilities.IsValid(owner)) return;

            if (owner.playerId == local.playerId)
            {
                // Owner: keep station at own pose, re-enter after teleports,
                // and sync the logical sector when it changes.
                stationTransform.position = local.GetPosition();
                stationTransform.rotation = local.GetRotation();
                if (!inStation)
                {
                    VRCStation station = (VRCStation)stationTransform.GetComponent(typeof(VRCStation));
                    if (station) station.UseStation(local);
                }
                if (sectorTeleport && syncedSector != sectorTeleport.logicalSector)
                {
                    syncedSector = sectorTeleport.logicalSector;
                    RequestSerialization();
                }
            }
            else
            {
                // Remote copy: display at the sector-relative position.
                int localSector = sectorTeleport ? sectorTeleport.logicalSector : 0;
                int delta = SectorMath.SectorDelta(localSector, syncedSector);
                Vector3 p = owner.GetPosition();
                SectorMath.RemotePosition(p.x, p.y, p.z, radius, delta,
                    out float rx, out float ry, out float rz);
                Quaternion q = owner.GetRotation();
                SectorMath.RemoteOrientation(q.x, q.y, q.z, q.w, delta,
                    out float qx, out float qy, out float qz, out float qw);
                stationTransform.position = new Vector3(rx, ry, rz);
                stationTransform.rotation = new Quaternion(qx, qy, qz, qw);
            }
        }
    }
}
