using UnityEngine;

namespace RollingRivals.Identity
{
    // "An RR match is loaded on this machine", for client-side looks (the to-go box art). Clients don't run the ECS, so
    // RRFeatures.IsMatch is false there; the match lot's view (MatchLotView, built from the floor plan the host sent) is
    // what every machine has. Lives on that view: true from its creation until it is destroyed with the scene.
    public sealed class ClientMatch : MonoBehaviour
    {
        private static int _live;

        public static bool Active => _live > 0;

        private void Awake() => _live++;

        // A client's pending leave after Abandon (Match/Abandon.cs).
        private void Update() => Match.RrAbandon.ClientTick();

        private void OnDestroy()
        {
            _live--;
            Match.RrAbandon.ClientReset();
        }
    }
}
