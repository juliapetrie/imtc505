using System;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Afterglow.EndRoom;

namespace Afterglow.EndRoom.Editor
{
    public static class AfterglowEndRoomBuilder
    {
        const string RootName = "Afterglow End Room";
        const string Folder = "Assets/Ming/Generated/End Room";
        const string PrefabPath = Folder + "/Afterglow End Room.prefab";
        const string SpritePath = "Assets/Ming/Art/Rounded Button.png";
        const string HeadsetSpritePath = "Assets/Ming/EndRoom/Art/Headset Rounded HD.png";
        static readonly Color Background = new Color32(25,24,32,255);
        static readonly Color Darker = new Color32(255,194,130,255);
        static readonly Color Lighter = new Color32(255,232,191,255);
        static readonly Color Title = new Color32(246,238,228,255);
        static readonly Color Body = new Color32(224,217,208,255);
        static readonly Color Hint = new Color32(185,180,175,255);
        static readonly Color Ink = new Color32(32,27,25,255);
        static readonly Vector2 DesignSize = new Vector2(900,340);

        [MenuItem("Tools/Afterglow End Room/1. Build and Install on Selected Screen")]
        public static void Install()
        {
            var selected = Selection.activeGameObject;
            if (EditorApplication.isPlayingOrWillChangePlaymode || selected == null ||
                EditorUtility.IsPersistent(selected) || !selected.scene.IsValid() ||
                PrefabStageUtility.GetCurrentPrefabStage() != null)
            { Dialog("Open the End Room scene in Edit Mode and select its World Space Canvas."); return; }
            var canvas = selected.GetComponent<Canvas>();
            var screen = selected.transform as RectTransform;
            if (canvas == null || screen == null || canvas.renderMode != RenderMode.WorldSpace)
            { Dialog("Select the room's World Space Canvas, normally Tutorial Info Screen."); return; }
            if (screen.Find("Afterglow Simple Tutorial") != null || screen.Find("Introduction + Stage 2") != null || screen.Find("Welcome Page") != null)
            { Dialog("Tutorial content is still present. In your separate End Room scene only, remove the tutorial UI instance before installing. Your original Tutorial scene should remain unchanged."); return; }
            var installed = screen.Find(RootName);
            if (installed != null) { Selection.activeGameObject = installed.gameObject; Debug.Log("Afterglow End Room: already installed. No changes made.", installed); return; }
            if (screen.rect.width <= 0 || screen.rect.height <= 0) { Dialog("The screen has zero width or height."); return; }
            if (!EditorUtility.DisplayDialog("Install End Room", "Install into scene: " + selected.scene.name + "\n\nOnly use this on the separate End Room scene. The original lobby prefab will not be applied or overwritten.", "Install", "Cancel")) return;
            var font = screen.GetComponentsInChildren<TMP_Text>(true).Select(t => t.font).FirstOrDefault(f => f != null) ?? TMP_Settings.defaultFontAsset;
            var prefab = GetOrBuild(font);
            if (prefab == null) return;
            Undo.IncrementCurrentGroup(); int group = Undo.GetCurrentGroup(); Undo.SetCurrentGroupName("Install Afterglow End Room");
            try
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, screen);
                Undo.RegisterCreatedObjectUndo(instance, "Install End Room UI");
                var r = (RectTransform)instance.transform;
                r.anchorMin = r.anchorMax = r.pivot = new Vector2(.5f,.5f);
                r.sizeDelta = DesignSize; r.anchoredPosition3D = Vector3.zero; r.localRotation = Quaternion.identity;
                r.localScale = Vector3.one * Mathf.Min(screen.rect.width / DesignSize.x, screen.rect.height / DesignSize.y);
                r.SetAsLastSibling(); PrefabUtility.RecordPrefabInstancePropertyModifications(r);
                foreach (var name in new[]{"Heading","Body Text","Amber Trim"})
                {
                    var old = screen.Find(name); if (old == null) continue;
                    Undo.RecordObject(old.gameObject,"Hide placeholder"); old.gameObject.SetActive(false);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(old.gameObject);
                }
                var backing = screen.GetComponent<Image>();
                if (backing != null) { Undo.RecordObject(backing,"Screen backing"); backing.color = Background; backing.raycastTarget = false; PrefabUtility.RecordPrefabInstancePropertyModifications(backing); }
                ConfigureRaycaster(canvas);
                EditorSceneManager.MarkSceneDirty(selected.scene);
                Selection.activeGameObject = instance;
                Debug.Log("Afterglow End Room: installed. Save the scene and test CONTINUE.", instance);
            }
            catch (Exception ex) { Debug.LogException(ex); Undo.RevertAllDownToGroup(group); Dialog(ex.Message); return; }
            Undo.CollapseUndoOperations(group);
        }

        [MenuItem("Tools/Afterglow End Room/2. Create Standalone UI Prefab")]
        public static void CreateStandalone()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var prefab = GetOrBuild(TMP_Settings.defaultFontAsset);
            if (prefab != null) { Selection.activeObject = prefab; EditorGUIUtility.PingObject(prefab); }
        }
        static GameObject GetOrBuild(TMP_FontAsset font)
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (existing != null) return existing;
            try { return Build(font); }
            catch (Exception ex) { Debug.LogException(ex); Dialog(ex.Message); return null; }
        }
        static GameObject Build(TMP_FontAsset font)
        {
            if (font == null) throw new InvalidOperationException("Import TMP Essential Resources or select a screen with an existing TMP font.");
            var sprite = LoadRounded();
            var headsetSprite = LoadOrCreateHeadsetSprite(sprite);
            Directory.CreateDirectory(Folder); AssetDatabase.Refresh();
            var root = new GameObject(RootName, typeof(RectTransform), typeof(AfterglowEndRoomFlow));
            root.layer = 5;
            try
            {
                var r = (RectTransform)root.transform; r.sizeDelta = DesignSize;
                var flow = root.GetComponent<AfterglowEndRoomFlow>();
                var ending = Page(r,"Ending Message Page");
                Label(ending,"Kicker","AFTERGLOW",font,16,Darker,.90f,600,26);
                Label(ending,"Title","Memories That Stay",font,37,Title,.76f,820,53,true);
                Shape(ending,"Divider",null,Darker,.5f,.65f,64,2);
                Label(ending,"Message 1","Our journey through campus has come to an end.",font,22,Body,.54f,830,30);
                Label(ending,"Message 2","But the warmth of the memories we made",font,22,Lighter,.44f,830,30);
                Label(ending,"Message 3","will stay with us long after we leave.",font,22,Lighter,.35f,830,30);
                var buttonRect = Child(ending,"Continue Button",.5f,.17f,410,50);
                var image = buttonRect.gameObject.AddComponent<Image>(); image.sprite = sprite; image.type = Image.Type.Sliced; image.color = Color.white; image.raycastTarget = true;
                var button = buttonRect.gameObject.AddComponent<Button>(); button.targetGraphic = image;
                button.transition = Selectable.Transition.ColorTint;
                var colors = button.colors; colors.normalColor = Darker; colors.highlightedColor = Lighter; colors.selectedColor = Lighter; colors.pressedColor = Darker; colors.disabledColor = new Color32(102,79,60,255); colors.fadeDuration = .06f; colors.colorMultiplier = 1f; button.colors = colors;
                var nav = button.navigation; nav.mode = Navigation.Mode.None; button.navigation = nav;
                Label(buttonRect,"Label","CONTINUE",font,23,Ink,.5f,400,46,true);
                UnityEventTools.AddPersistentListener(button.onClick,flow.ShowHeadsetInstruction);
                image.canvasRenderer.SetColor(Darker);

                var headset = Page(r,"Remove Headset Page");
                Label(headset,"Kicker","AFTERGLOW  ·  THE END",font,16,Darker,.92f,650,26);
                Label(headset,"Title","Thank You for Playing",font,36,Title,.78f,820,52,true);
                var art = Child(headset,"Headset Illustration",.5f,.50f,260,132);
                // Independent native UI Images, not a flattened screenshot or custom mesh.
                Shape(art,"Headset Strap",headsetSprite,new Color32(171,167,164,255),.5f,.35f,170,18);
                Shape(art,"Headset Shell",headsetSprite,new Color32(216,212,205,255),.5f,.29f,152,76,0,.50f);
                Shape(art,"Visor",headsetSprite,new Color32(66,65,74,255),.5f,.29f,120,48,0,.60f);
                Shape(art,"Visor Highlight",headsetSprite,Lighter,.5f,.41f,76,3);
                Shape(art,"Lift Arrow Stem",null,Darker,.5f,.83f,4,30);
                Shape(art,"Lift Arrow Left",null,Darker,.5f-7f/260f,.94f-7f/132f,4,20,-45);
                Shape(art,"Lift Arrow Right",null,Darker,.5f+7f/260f,.94f-7f/132f,4,20,45);
                // End page contains no interactive element and never auto-advances.
                Label(headset,"Remove Headset Instruction","You may now remove your headset.",font,28,Lighter,.20f,850,43,true);
                Label(headset,"Closing Message","Thank you for experiencing Afterglow.",font,18,Hint,.08f,820,28);
                var serialized = new SerializedObject(flow);
                serialized.FindProperty("endingPage").objectReferenceValue = ending.gameObject;
                serialized.FindProperty("headsetPage").objectReferenceValue = headset.gameObject;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                ending.gameObject.SetActive(true); headset.gameObject.SetActive(false);
                var prefab = PrefabUtility.SaveAsPrefabAsset(root,PrefabPath,out bool success);
                if (!success || prefab == null) throw new IOException("Could not save " + PrefabPath);
                AssetDatabase.SaveAssets(); return prefab;
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
        static RectTransform Child(RectTransform parent,string name,float x,float y,float w,float h)
        {
            var go = new GameObject(name,typeof(RectTransform)); go.layer = parent.gameObject.layer;
            var r = (RectTransform)go.transform; r.SetParent(parent,false); r.anchorMin = r.anchorMax = new Vector2(x,y);
            r.pivot = new Vector2(.5f,.5f); r.sizeDelta = new Vector2(w,h); r.anchoredPosition3D = Vector3.zero;
            return r;
        }
        static RectTransform Page(RectTransform parent,string name)
        {
            var r = Child(parent,name,.5f,.5f,900,340); r.anchorMin=Vector2.zero; r.anchorMax=Vector2.one; r.offsetMin=r.offsetMax=Vector2.zero;
            var im = r.gameObject.AddComponent<Image>(); im.color=Background; im.raycastTarget=false; return r;
        }
        static void Shape(RectTransform p,string name,Sprite sprite,Color color,float x,float y,float w,float h,float rotation=0,float ppu=1)
        {
            var r=Child(p,name,x,y,w,h); r.localRotation=Quaternion.Euler(0,0,rotation);
            var im=r.gameObject.AddComponent<Image>(); im.color=color; im.raycastTarget=false;
            if(sprite!=null){im.sprite=sprite;im.type=Image.Type.Sliced;im.pixelsPerUnitMultiplier=ppu;}
        }
        static void Label(RectTransform parent,string name,string text,TMP_FontAsset font,float size,Color color,float y,float w,float h,bool bold=false)
        {
            var t=Child(parent,name,.5f,y,w,h).gameObject.AddComponent<TextMeshProUGUI>();
            t.font=font;t.text=text;t.fontSize=size;t.color=color;t.fontStyle=bold?FontStyles.Bold:FontStyles.Normal;
            t.alignment=TextAlignmentOptions.Center;t.raycastTarget=false;t.enableAutoSizing=false;
        }
        // Reuse the tutorial sprite without changing its GUID or import settings.
        static Sprite LoadRounded()
        {
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(SpritePath);
            if (sprite == null)
                throw new FileNotFoundException("Missing shared Sprite: " + SpritePath + "\nCheck Texture Type = Sprite (2D and UI), Sprite Mode = Single.");
            if (sprite.border.x <= 0 || sprite.border.y <= 0 || sprite.border.z <= 0 || sprite.border.w <= 0)
                throw new InvalidOperationException("The shared sprite needs a nonzero border on all four sides for Sliced UI. Check Sprite Editor: " + SpritePath);
            return sprite;
        }

        // Create a separate high-resolution, white rounded sprite for the large illustration.
        // The 64px shared button remains untouched. Matching border/PPU ratios keep
        // the 9-slice corners the same size in UI coordinates.
        static Sprite LoadOrCreateHeadsetSprite(Sprite shared)
        {
            const int size = 512;
            const float radius = 80f;
            float scale = size / shared.rect.width;
            var border = shared.border * scale;
            float ppu = shared.pixelsPerUnit * scale;
            if (!File.Exists(HeadsetSpritePath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(HeadsetSpritePath));
                var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
                try
                {
                    var pixels = new Color32[size * size];
                    for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float qx = Mathf.Abs(x + .5f - size * .5f) - (size * .5f - radius);
                        float qy = Mathf.Abs(y + .5f - size * .5f) - (size * .5f - radius);
                        float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
                        float distance = outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
                        byte alpha = (byte)Mathf.RoundToInt(Mathf.Clamp01(.5f - distance) * 255f);
                        pixels[y * size + x] = new Color32(255, 255, 255, alpha);
                    }
                    texture.SetPixels32(pixels);
                    texture.Apply(false, false);
                    File.WriteAllBytes(HeadsetSpritePath, texture.EncodeToPNG());
                }
                finally { UnityEngine.Object.DestroyImmediate(texture); }
            }
            AssetDatabase.ImportAsset(HeadsetSpritePath, ImportAssetOptions.ForceSynchronousImport);
            var importer = AssetImporter.GetAtPath(HeadsetSpritePath) as TextureImporter;
            if (importer == null) throw new IOException("Unable to import " + HeadsetSpritePath);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(settings);
            importer.spriteBorder = border;
            importer.spritePixelsPerUnit = ppu;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.filterMode = FilterMode.Bilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.maxTextureSize = size;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            // Ensure the Android build does not downscale or compress this dedicated UI sprite.
            var android = importer.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.maxTextureSize = size;
            android.format = TextureImporterFormat.RGBA32;
            android.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SetPlatformTextureSettings(android);
            importer.SaveAndReimport();
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(HeadsetSpritePath);
            if (sprite == null) throw new IOException("Cannot load HD headset sprite: " + HeadsetSpritePath);
            return sprite;
        }

        // The button uses the shared sprite; the four rounded headset shapes use HD.
        static readonly string[] RoundedImagePaths = {
            "Ending Message Page/Continue Button",
            "Remove Headset Page/Headset Illustration/Headset Strap",
            "Remove Headset Page/Headset Illustration/Headset Shell",
            "Remove Headset Page/Headset Illustration/Visor",
            "Remove Headset Page/Headset Illustration/Visor Highlight"
        };

        static int RebindRoundedImages(GameObject root, Sprite buttonSprite, Sprite headsetSprite, bool sceneUndo, bool headsetOnly)
        {
            int changed = 0;
            foreach (var path in RoundedImagePaths)
            {
                bool isButton = path == RoundedImagePaths[0];
                if (headsetOnly && isButton) continue;
                Sprite sprite = isButton ? buttonSprite : headsetSprite;
                var t = root.transform.Find(path);
                var image = t == null ? null : t.GetComponent<Image>();
                if (image == null) { Debug.LogWarning("Afterglow End Room: image not found: " + path, root); continue; }
                if (image.sprite == sprite && image.overrideSprite == sprite && image.type == Image.Type.Sliced) continue;
                if (sceneUndo) Undo.RecordObject(image, "Reuse shared rounded sprite");
                image.sprite = sprite;
                image.overrideSprite = null;
                image.type = Image.Type.Sliced;
                if (sceneUndo) PrefabUtility.RecordPrefabInstancePropertyModifications(image);
                else EditorUtility.SetDirty(image);
                changed++;
            }
            return changed;
        }

        [MenuItem("Tools/Afterglow End Room/3. Reuse Shared Rounded Sprite")]
        public static void ReuseSharedRoundedSprite() { UpdateRoundedSprites(false); }

        [MenuItem("Tools/Afterglow End Room/4. Sharpen Headset Illustration")]
        public static void SharpenHeadsetIllustration() { UpdateRoundedSprites(true); }

        static void UpdateRoundedSprites(bool headsetOnly)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage() != null)
            { Dialog("Exit Play Mode and Prefab Mode before running this tool."); return; }
            try
            {
                var sprite = LoadRounded();
                var selected = Selection.activeGameObject;
                GameObject sceneRoot = null;
                if (selected != null && !EditorUtility.IsPersistent(selected) && selected.scene.IsValid())
                {
                    for (var t = selected.transform; t != null; t = t.parent)
                        if (t.GetComponent<AfterglowEndRoomFlow>() != null) { sceneRoot = t.gameObject; break; }
                    if (sceneRoot == null)
                    {
                        var child = selected.transform.Find(RootName);
                        if (child != null && child.GetComponent<AfterglowEndRoomFlow>() != null) sceneRoot = child.gameObject;
                    }
                }
                bool hasPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null;
                if (!hasPrefab && sceneRoot == null) { Dialog("No generated End Room found. Build it first."); return; }
                if (!EditorUtility.DisplayDialog("Update End Room artwork", "Update the generated End Room prefab (if present) and the selected End Room scene instance (if selected).\n\nHeadset: 512 x 512 dedicated sprite.\nContinue button: " + (headsetOnly ? "unchanged" : "shared sprite") + "\n\nNo layout or flow changes. Save or commit existing work before proceeding.", "Update", "Cancel")) return;
                var headsetSprite = LoadOrCreateHeadsetSprite(sprite);
                int assetChanges = 0, sceneChanges = 0;
                if (hasPrefab)
                {
                    var contents = PrefabUtility.LoadPrefabContents(PrefabPath);
                    try
                    {
                        if (contents.GetComponent<AfterglowEndRoomFlow>() == null) throw new InvalidOperationException("Unexpected prefab at " + PrefabPath);
                        assetChanges = RebindRoundedImages(contents, sprite, headsetSprite, false, headsetOnly);
                        if (assetChanges > 0)
                        {
                            PrefabUtility.SaveAsPrefabAsset(contents, PrefabPath, out bool saved);
                            if (!saved) throw new IOException("Could not update " + PrefabPath);
                        }
                    }
                    finally { PrefabUtility.UnloadPrefabContents(contents); }
                    AssetDatabase.SaveAssets();
                }
                if (sceneRoot != null)
                {
                    sceneChanges = RebindRoundedImages(sceneRoot, sprite, headsetSprite, true, headsetOnly);
                    if (sceneChanges > 0) EditorSceneManager.MarkSceneDirty(sceneRoot.scene);
                }
                Debug.Log("Afterglow End Room: rounded sprite update complete. Prefab images: " + assetChanges + ", selected scene images: " + sceneChanges + ". Save the scene. Other instances inherit the prefab unless locally overridden.");
            }
            catch (Exception ex) { Debug.LogException(ex); Dialog(ex.Message); }
        }
        static void ConfigureRaycaster(Canvas canvas)
        {
            const string n="UnityEngine.XR.Interaction.Toolkit.UI.TrackedDeviceGraphicRaycaster";
            var type=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType(n,false)).FirstOrDefault(t=>t!=null);
            if(type!=null && typeof(Component).IsAssignableFrom(type))
            {
                var existing=canvas.GetComponent(type) as Behaviour;
                if(existing==null) Undo.AddComponent(canvas.gameObject,type);
                else if(!existing.enabled){Undo.RecordObject(existing,"Enable XR raycaster");existing.enabled=true;PrefabUtility.RecordPrefabInstancePropertyModifications(existing);}
            }
            else Debug.LogWarning("Afterglow End Room: add Tracked Device Graphic Raycaster manually for XRI.",canvas);
            if(UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Length!=1)
                Debug.LogWarning("Afterglow End Room: verify exactly one active EventSystem with XR UI Input Module.",canvas);
            if(canvas.worldCamera==null) Debug.LogWarning("Afterglow End Room: verify the XR Camera / Event Camera configuration.",canvas);
        }
        static void Dialog(string message){EditorUtility.DisplayDialog("Afterglow End Room",message,"OK");}
    }
}
