#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using static UnityEngine.GraphicsBuffer;

[CustomEditor(typeof(RagRuntime))]
public class RagRuntimeEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var rt = (RagRuntime)target;
        GUILayout.Space(8);
        if (GUILayout.Button("Index (StreamingAssets/data)")) rt.Index();
        if (GUILayout.Button("Ask")) rt.Ask(null);
    }
}
#endif