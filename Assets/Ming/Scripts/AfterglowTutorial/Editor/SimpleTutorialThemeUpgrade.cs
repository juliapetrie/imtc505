using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Afterglow.SimpleTutorial;

namespace Afterglow.SimpleTutorial.Editor
{
    // Only changes the Simple Tutorial UI and its five known art source files.
    public static class SimpleTutorialThemeUpgrade
    {
        const string RootName = "Afterglow Simple Tutorial";
        const string PrefabPath = "Assets/Ming/Generated/Simple Tutorial/Afterglow Simple Tutorial.prefab";
        static readonly Color32 Lighter = new Color32(255,232,191,255);
        static readonly Color32 Darker = new Color32(255,194,130,255);
        static readonly string[] Names = {"LookAround", "Move", "Turn", "Select", "GrabRelease"};
        static readonly string[] ArtDirs = {"Assets/Ming/Art/VectorData", "Assets/Ming/SimpleTutorial/Art/VectorData"};
        static readonly string[] SvgDirs = {"Assets/SVG_Source", "Assets/Ming/SVG_Source", "Assets/Ming/Art/SVG_Source", "Assets/Ming/SimpleTutorial/SVG_Source"};
        // Original mesh palette + colors produced by the orange builder's Accent().
        static readonly HashSet<string> LightKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {"EACB97", "EAD5B4", "FF8C00", "FF8B00", "FF8D00", "FFF0B6", "FFE8BF"};
        static readonly HashSet<string> DarkKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {"DAB483", "BF9763", "987348", "C5A079", "BA9569", "FF7A00", "FF8700", "FF8600", "FF8800", "F77600", "F77500", "F77700", "C55E00", "C45E00", "C65E00", "FFB100", "FFC282"};

        [MenuItem("Tools/Afterglow Simple Tutorial/3. Apply Lighter + Darker Theme")]
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage() != null)
            { EditorUtility.DisplayDialog("Afterglow theme", "Exit Play Mode and Prefab Mode, then select the tutorial root in the scene.", "OK"); return; }
            var selected = Selection.activeGameObject;
            var root = FindRoot(selected);
            if (root == null || EditorUtility.IsPersistent(root) || !root.scene.IsValid() || !root.scene.isLoaded)
            { EditorUtility.DisplayDialog("Afterglow theme", "Select Afterglow Simple Tutorial or Tutorial Info Screen in the open Tutorial scene.", "OK"); return; }
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (asset == null || asset.GetComponent<SimpleTutorialFlow>() == null)
            { EditorUtility.DisplayDialog("Afterglow theme", "Expected tutorial prefab not found: " + PrefabPath + "\nNo changes made. Restore the expected prefab path first.", "OK"); return; }
            if (!EditorUtility.DisplayDialog("Apply Afterglow theme", "Update the selected tutorial, its generated prefab, and known VectorData/SVG source colors?\nLayout, geometry and button events are preserved. Commit or back up first; asset edits are not covered by scene Undo.", "Apply", "Cancel")) return;
            int group = -1;
            try
            {
                // Apply only to the intended asset, never to the surrounding lobby prefab.
                GameObject contents = PrefabUtility.LoadPrefabContents(PrefabPath);
                int assetChanges;
                try
                {
                    assetChanges = Recolor(contents, false);
                    if (assetChanges > 0)
                    {
                        PrefabUtility.SaveAsPrefabAsset(contents, PrefabPath, out bool ok);
                        if (!ok) throw new IOException("Could not save tutorial prefab.");
                    }
                }
                finally { PrefabUtility.UnloadPrefabContents(contents); }

                // Update scene overrides (including inactive pages) without replacing any objects.
                Undo.IncrementCurrentGroup(); group = Undo.GetCurrentGroup();
                Undo.SetCurrentGroupName("Apply Afterglow theme to scene");
                int sceneChanges = Recolor(root, true);
                if (sceneChanges > 0) EditorSceneManager.MarkSceneDirty(root.scene);
                int jsonChanges = RecolorFiles(ArtDirs, ".json", true);
                int svgChanges = RecolorFiles(SvgDirs, ".svg", false);
                AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
                string report = $"Prefab components changed: {assetChanges}\nScene components changed: {sceneChanges}\nVectorData files changed: {jsonChanges}\nSVG files changed: {svgChanges}\nSave the open scene (Ctrl+S).";
                Debug.Log("Afterglow theme applied. " + report, root);
                EditorUtility.DisplayDialog("Afterglow theme applied", report, "OK");
            }
            catch (Exception e)
            { Debug.LogException(e); EditorUtility.DisplayDialog("Afterglow theme", "Update stopped: " + e.Message + "\nSome earlier changes may already have been saved. Check Console and Git diff.", "OK"); }
            finally { if (group >= 0) Undo.CollapseUndoOperations(group); }
        }

        static GameObject FindRoot(GameObject selected)
        {
            if (selected == null) return null;
            for (Transform t = selected.transform; t != null; t = t.parent)
                if (t.name == RootName && t.GetComponent<SimpleTutorialFlow>() != null) return t.gameObject;
            if (selected.name == "Tutorial Info Screen")
            {
                var child = selected.transform.Find(RootName);
                if (child != null && child.GetComponent<SimpleTutorialFlow>() != null) return child.gameObject;
            }
            return null;
        }
        static bool TryMap(Color old, out Color next)
        {
            Color32 c = old;
            string key = $"{c.r:X2}{c.g:X2}{c.b:X2}";
            Color32 mapped;
            if (LightKeys.Contains(key)) mapped = Lighter;
            else if (DarkKeys.Contains(key)) mapped = Darker;
            else { next = old; return false; }
            // Preserve existing transparency.
            next = new Color(mapped.r/255f, mapped.g/255f, mapped.b/255f, old.a);
            return true;
        }
        static void Before(UnityEngine.Object obj, bool undo)
        { if (undo) Undo.RecordObject(obj, "Afterglow theme"); }
        static void After(UnityEngine.Object obj, bool scene)
        {
            EditorUtility.SetDirty(obj);
            if (scene && PrefabUtility.IsPartOfPrefabInstance(obj)) PrefabUtility.RecordPrefabInstancePropertyModifications(obj);
        }
        static int Recolor(GameObject root, bool scene)
        {
            int count = 0;
            var buttonGraphics = new HashSet<Graphic>();
            foreach (var b in root.GetComponentsInChildren<Button>(true))
            {
                var g = b.targetGraphic;
                if (g != null) buttonGraphics.Add(g);
                var cb = b.colors;
                var updated = cb;
                updated.normalColor = Darker;
                updated.highlightedColor = Lighter;
                updated.selectedColor = Lighter;
                updated.pressedColor = Darker;
                updated.colorMultiplier = 1f;
                updated.fadeDuration = .06f;
                // Keep the existing disabled color, navigation, events and sprite.
                if (!cb.Equals(updated) || b.transition != Selectable.Transition.ColorTint)
                { Before(b,scene); b.transition = Selectable.Transition.ColorTint; b.colors = updated; After(b,scene); count++; }
                if (g != null)
                {
                    // Color Tint multiplies Graphic.color. White avoids a double tint.
                    if (g.color != Color.white) { Before(g,scene); g.color = Color.white; After(g,scene); count++; }
                    g.canvasRenderer.SetColor(b.interactable ? (Color)Darker : updated.disabledColor);
                }
            }
            foreach (var g in root.GetComponentsInChildren<Graphic>(true))
            {
                if (buttonGraphics.Contains(g)) continue;
                if (!(g is Image) && !(g is TMP_Text) && !(g is SimpleTutorialVectorGraphic)) continue;
                if (!TryMap(g.color, out Color next) || g.color == next) continue;
                Before(g,scene); g.color = next; g.SetVerticesDirty(); After(g,scene); count++;
            }
            return count;
        }
        static int RecolorFiles(string[] dirs, string extension, bool required)
        {
            int changed = 0;
            foreach (string name in Names)
            {
                bool found = false;
                foreach (string dir in dirs)
                {
                    string path = dir + "/" + name + extension;
                    if (!File.Exists(path)) continue;
                    found = true;
                    string old = File.ReadAllText(path);
                    // Only replace exact hex colors; preserve all vertices, paths, and layout data.
                    string next = Regex.Replace(old, @"#([0-9a-fA-F]{6})(?![0-9a-fA-F])", m =>
                    {
                        string k = m.Groups[1].Value;
                        if (LightKeys.Contains(k)) return "#FFE8BF";
                        if (DarkKeys.Contains(k)) return "#FFC282";
                        return m.Value;
                    });
                    if (old != next) { File.WriteAllText(path,next); changed++; }
                }
                if (!found && required) Debug.LogWarning("Afterglow: missing VectorData source for " + name + ". Existing prefab meshes were still updated.");
            }
            return changed;
        }
    }
}
