// Optional, editor-side sanity checks for the shared procedural assets.
// This checks geometry and texture budgets, not the actual gameplay render or performance.
using System;
using UnityEditor;
using UnityEngine;
using DriveSim.Game;

namespace DriveSim.EditorTools
{
    public static class VisualLookValidation
    {
        [MenuItem("DriveSim/Validate visual assets")]
        public static void Validate()
        {
            CheckMesh(VisualLook.ChamferedBox, 100, new Vector3(1f, 1f, 1f), 0.01f);
            CheckMesh(VisualLook.FacetedSphere, 100, Vector3.one, 0.13f);
            CheckMesh(VisualLook.SteeringRing, 300, new Vector3(0.404f, 0.404f, 0.034f), 0.008f);
            CheckTexture(VisualLook.Asphalt, "asphalt", 1024, 512);   // the photograph since 2027-01-02, or the drawn one where it is missing
            CheckTexture(VisualLook.Paving, "paving", 1024, 512);
            CheckTexture(VisualLook.Island, "island", 256);
            Require(VisualLook.Asphalt == VisualLook.Asphalt && VisualLook.ChamferedBox == VisualLook.ChamferedBox,
                "Procedural assets should be shared, not generated for each renderer.");
            Require(VisualLook.LearnerPaint.b > VisualLook.LearnerPaint.r && VisualLook.LearnerPaint.b > VisualLook.LearnerPaint.g,
                "The learner car must remain blue.");
            Debug.Log("DriveSim visual assets: mesh sizes, triangle budgets, winding/area, texture mipmaps and cache checks passed. Still drive both sandbox scenes and check frame time on the target device.");
        }

        static void CheckMesh(Mesh mesh, int maxTriangles, Vector3 expectedSize, float tolerance)
        {
            Require(mesh != null, "Missing shared mesh");
            Vector3[] v = mesh.vertices, n = mesh.normals;
            int[] t = mesh.triangles;
            Require(t.Length > 0 && t.Length % 3 == 0 && t.Length / 3 <= maxTriangles, mesh.name + ": triangle budget");
            Require(n.Length == v.Length, mesh.name + ": normals");
            Require((mesh.bounds.size - expectedSize).magnitude <= tolerance, mesh.name + ": unexpected bounds " + mesh.bounds.size);
            for (int i = 0; i < t.Length; i += 3)
            {
                Require(t[i] >= 0 && t[i] < v.Length && t[i + 1] >= 0 && t[i + 1] < v.Length && t[i + 2] >= 0 && t[i + 2] < v.Length,
                    mesh.name + ": invalid triangle index");
                Vector3 cross = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                Require(cross.sqrMagnitude > 1e-12f, mesh.name + ": degenerate triangle");
                Require(Vector3.Dot(cross.normalized, n[t[i]]) > 0.9f, mesh.name + ": inconsistent face normal");
            }
        }

        static void CheckTexture(Texture2D tex, string name, int size, int other = 0)
        {
            Require(tex != null && tex.width == tex.height && (tex.width == size || tex.width == other) && tex.mipmapCount > 1,
                name + ": expected " + size + "px mipmapped texture");
            Require(tex.wrapMode == TextureWrapMode.Repeat && tex.filterMode == FilterMode.Trilinear,
                name + ": surface sampling");
        }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("DriveSim visual asset check: " + message);
        }
    }
}
