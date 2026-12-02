using System.IO;
using UnityEditor;
using UnityEngine;

[CustomPropertyDrawer(typeof(PortalSceneAttribute))]
public sealed class PortalSceneDrawer : PropertyDrawer
{
    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        EditorGUI.BeginProperty(position, label, property);
        string stored = property.stringValue;
        var scene = Resolve(stored);
        EditorGUI.BeginChangeCheck();
        scene = (SceneAsset)EditorGUI.ObjectField(position, label, scene, typeof(SceneAsset), false);
        if (EditorGUI.EndChangeCheck())
        {
            string path = AssetDatabase.GetAssetPath(scene);
            property.stringValue = scene ? path.Substring(0, path.Length - ".unity".Length) : string.Empty;
        }
        EditorGUI.EndProperty();
    }

    private static SceneAsset Resolve(string stored)
    {
        if (string.IsNullOrEmpty(stored)) return null;
        if (stored.StartsWith("Assets/"))
            return AssetDatabase.LoadAssetAtPath<SceneAsset>(stored + ".unity");

        // Older portals store only the name; display those assignments without rewriting them.
        foreach (var guid in AssetDatabase.FindAssets(stored + " t:Scene"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (Path.GetFileNameWithoutExtension(path) == stored)
                return AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
        }
        return null;
    }
}
