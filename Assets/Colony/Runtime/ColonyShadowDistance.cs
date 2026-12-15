using UdonSharp;
using VRC.SDK3.Rendering;

namespace Colony
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ColonyShadowDistance : UdonSharpBehaviour
    {
        public float low, medium, high, mobile;

        private void Start()
        {
            VRCQualitySettings.SetShadowDistance(low, medium, high, mobile);
        }
    }
}
