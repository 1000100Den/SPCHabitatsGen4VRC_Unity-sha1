using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace Colony
{
    // RRP: each player owns a PlayerObject with a station. The owner stays in
    // the station and syncs their logical sector; every other client moves
    // the remote copy's station to the sector-relative display position.
    [UdonBehaviourSyncMode(BehaviourSyncMode.Continuous)]
    public class RemotePlayerStation : UdonSharpBehaviour
    {
        public float radius;
        public float sectorWidthDegrees = SectorMath.Step;
        public Transform stationTransform;
        public SectorTeleport sectorTeleport;

        [UdonSynced] public int syncedSector;
        [UdonSynced] public Vector3 syncedOriginPosition;
        [UdonSynced] public Quaternion syncedOriginRotation;

        private VRCPlayerApi owner;
        private bool inStation;
        private bool receivedPose;
        private bool initializedPose;
        private Vector3 displayOriginPosition;
        private Quaternion displayOriginRotation;

        public override void OnDeserialization()
        {
            // Ignore the default zero quaternion before the owner's first pose.
            receivedPose = Quaternion.Dot(syncedOriginRotation, syncedOriginRotation) > 0f;
        }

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

            VRCStation stationComp = (VRCStation)stationTransform.GetComponent(typeof(VRCStation));
            if (stationComp)
                stationComp.PlayerMobility = owner.playerId == local.playerId
                    ? VRCStation.Mobility.Mobile
                    : VRCStation.Mobility.ImmobilizeForVehicle;

            if (owner.playerId == local.playerId)
            {
                // Owner: mobile station follows the player by itself; moving
                // it here would fight the player controller. Only re-enter
                // after teleports and sync the logical sector.
                if (!inStation)
                {
                    // Align the station to the player before re-entering so
                    // re-entry does not reset the player's orientation.
                    stationTransform.position = local.GetPosition();
                    stationTransform.rotation = local.GetRotation();
                    VRCStation station = (VRCStation)stationTransform.GetComponent(typeof(VRCStation));
                    if (station) station.UseStation(local);
                }
                if (sectorTeleport)
                {
                    syncedSector = sectorTeleport.logicalSector;
                    Vector3 p = local.GetPosition();
                    SectorMath.ToOrigin(p.x, p.y, p.z, radius, syncedSector,
                        out float ox, out float oy, out float oz, sectorWidthDegrees);
                    syncedOriginPosition = new Vector3(ox, oy, oz);
                    Quaternion q = local.GetRotation();
                    SectorMath.RemoteOrientation(q.x, q.y, q.z, q.w, syncedSector,
                        out float qx, out float qy, out float qz, out float qw, sectorWidthDegrees);
                    syncedOriginRotation = new Quaternion(qx, qy, qz, qw);
                }
            }
        }

        // SectorTeleport updates the observer's frame in Update. Apply that
        // change immediately, even while a remote move is still smoothing.
        private void LateUpdate()
        {
            if (!receivedPose || !Utilities.IsValid(owner) || owner.isLocal) return;

            float blend = SectorMath.RemoteBlend(Time.deltaTime, initializedPose);
            if (blend >= 1f)
            {
                displayOriginPosition = syncedOriginPosition;
                displayOriginRotation = syncedOriginRotation;
                initializedPose = true;
            }
            else
            {
                displayOriginPosition = Vector3.Lerp(displayOriginPosition, syncedOriginPosition, blend);
                displayOriginRotation = Quaternion.Slerp(displayOriginRotation, syncedOriginRotation, blend);
            }

            int localSector = sectorTeleport ? sectorTeleport.logicalSector : 0;
            Vector3 p = displayOriginPosition;
            SectorMath.FromOrigin(p.x, p.y, p.z, radius, localSector,
                out float rx, out float ry, out float rz, sectorWidthDegrees);
            Quaternion q = displayOriginRotation;
            SectorMath.RemoteOrientation(q.x, q.y, q.z, q.w, -localSector,
                out float qx, out float qy, out float qz, out float qw, sectorWidthDegrees);
            stationTransform.position = new Vector3(rx, ry, rz);
            stationTransform.rotation = new Quaternion(qx, qy, qz, qw);
        }
    }
}
