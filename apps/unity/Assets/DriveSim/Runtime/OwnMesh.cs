// Takes its mesh with it when it goes. In a file of its own, or Unity cannot find it again in a saved scene.
using UnityEngine;

namespace DriveSim.Game
{
    public sealed class OwnMesh : MonoBehaviour
    {
        [System.NonSerialized] public Mesh Mesh;
        void OnDestroy() { if (Mesh == null) return; if (Application.isPlaying) Destroy(Mesh); else DestroyImmediate(Mesh); }
    }
}
