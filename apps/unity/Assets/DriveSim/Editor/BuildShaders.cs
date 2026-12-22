// Lamps, road paint and dashboards ask for "Unlit/Color" by name while the game runs (Shader.Find). Nothing in the
// scenes refers to it, so Unity left it out of player builds, and they crashed on tracks with traffic lights
// (seen on Kirill's PC, 2026-12-22). Before every build this puts it in Project Settings > Graphics > Always
// Included Shaders if it is not there.
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace DriveSim.EditorTools
{
    sealed class BuildShaders : IPreprocessBuildWithReport
    {
        static readonly string[] Needed = { "Unlit/Color", "Unlit/Texture" };
        public int callbackOrder { get { return 0; } }

        public void OnPreprocessBuild(BuildReport report)
        {
            var settings = new SerializedObject(GraphicsSettings.GetGraphicsSettings());
            SerializedProperty list = settings.FindProperty("m_AlwaysIncludedShaders");
            foreach (string name in Needed)
            {
                Shader shader = Shader.Find(name);
                if (shader == null) throw new BuildFailedException("BuildShaders: no shader called " + name);
                bool there = false;
                for (int i = 0; i < list.arraySize; i++) if (list.GetArrayElementAtIndex(i).objectReferenceValue == shader) there = true;
                if (there) continue;
                list.InsertArrayElementAtIndex(list.arraySize);
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = shader;
            }
            if (settings.ApplyModifiedPropertiesWithoutUndo()) AssetDatabase.SaveAssets();
        }
    }
}
