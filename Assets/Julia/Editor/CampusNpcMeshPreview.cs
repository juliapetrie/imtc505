using System.Collections.Generic;
using Julia.Scripts;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
internal static class CampusNpcMeshPreview
{
    private sealed class Preview
    {
        public VRHandshake source;
        public GameObject model;
        public Renderer capsule;
        public bool previousForceOff;
    }

    private static readonly Dictionary<NPCController, Preview> previews = new();

    static CampusNpcMeshPreview()
    {
        EditorApplication.delayCall += Refresh;
        EditorApplication.hierarchyChanged += Refresh;
        Undo.undoRedoPerformed += Refresh;
        Undo.postprocessModifications += OnInspectorEdit;
        AssemblyReloadEvents.beforeAssemblyReload += Clear;
        EditorApplication.quitting += Clear;
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.ExitingEditMode) Clear();
            if (state == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += Refresh;
        };
    }

    private static UndoPropertyModification[] OnInspectorEdit(UndoPropertyModification[] changes)
    {
        foreach (var change in changes)
        {
            if (change.currentValue.target is NPCController)
            {
                EditorApplication.delayCall += Refresh;
                break;
            }
        }
        return changes;
    }

    private static void Refresh()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
        var stale = new HashSet<NPCController>(previews.Keys);
        foreach (var npc in Object.FindObjectsByType<NPCController>(FindObjectsInactive.Include))
        {
            if (npc.HasPlacedPreview || !npc.gameObject.scene.isLoaded || EditorSceneManager.IsPreviewScene(npc.gameObject.scene)) continue;
            var settings = new SerializedObject(npc);
            var source = settings.FindProperty("characterPrefab").objectReferenceValue as VRHandshake;
            var capsule = settings.FindProperty("capsuleRenderer").objectReferenceValue as Renderer;
            if (!source || !capsule) continue;
            stale.Remove(npc);
            if (previews.TryGetValue(npc, out var current))
            {
                if (current.model && current.source == source && current.capsule == capsule) continue;
                Remove(current);
            }

            var model = Object.Instantiate(source.gameObject, npc.transform, false);
            model.transform.localPosition = Vector3.zero;
            model.hideFlags = HideFlags.HideInHierarchy | HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;
            previews[npc] = new Preview
            {
                source = source, model = model, capsule = capsule, previousForceOff = capsule.forceRenderingOff
            };
            capsule.forceRenderingOff = true;
        }
        foreach (var npc in stale)
        {
            Remove(previews[npc]);
            previews.Remove(npc);
        }
    }

    private static void Remove(Preview preview)
    {
        if (preview.capsule) preview.capsule.forceRenderingOff = preview.previousForceOff;
        if (preview.model) Object.DestroyImmediate(preview.model);
    }

    private static void Clear()
    {
        foreach (var preview in previews.Values) Remove(preview);
        previews.Clear();
    }
}
