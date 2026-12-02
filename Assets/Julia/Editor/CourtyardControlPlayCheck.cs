using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.XR.CoreUtils;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;
using Obj = UnityEngine.Object;
using Controls = UnityEngine.InputSystem.CommonUsages;

[InitializeOnLoad]
public static class CourtyardControlPlayCheck
{
    const string ScenePath = "Assets/Alex/Scenes/FINALSCENESETUP/Courtyard_Final.unity";
    const string Request = "Temp/CourtyardControlTest.request";
    const string Output = "Temp/CourtyardControlTest.log";
    const string Running = "CourtyardControlTest_OwnPlay";
    static XRSimulatedController left, right;
    static XRSimulatedControllerState ls, rs;
    static XROrigin origin;
    static XRRayInteractor ray;
    static CampusHelpMenu help;
    static Transform thigh, otherThigh;
    static Quaternion rest, sideRest, rotation;
    static Vector3 from, aimPoint;
    static float largest, both, turn, beforeMove;
    static double start;
    static int phase;
    static int frame;
    static CourtyardControlPlayCheck() { EditorApplication.update += Update; }
    static T Field<T>(Obj o, string key) where T : Obj => new SerializedObject(o).FindProperty(key).objectReferenceValue as T;
    static void Log(string s) => File.AppendAllText(Output, s + Environment.NewLine);
    static void Require(bool ok, string why) {if(!ok) throw new Exception(why);}
    static void Update()
    {
        try
        {
            if (!SessionState.GetBool(Running,false))
            {
                if(!File.Exists(Request) || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
                File.Delete(Request);
                File.WriteAllText(Output, "Checking saved courtyard" + Environment.NewLine);
                Scene preview = EditorSceneManager.OpenPreviewScene(ScenePath);
                try
                {
                    var root = preview.GetRootGameObjects().Single(g => g.name == "UpdatedPlayer");
                    var loc = root.GetComponent<CourtyardLocomotion>();
                    var eye = Field<XROrigin>(loc,"origin");
                    var tpRay = Field<XRRayInteractor>(loc,"teleportRay");
                    var tp = Field<TeleportationProvider>(loc,"teleportProvider");
                    var ui = Field<CampusHelpMenu>(loc,"help");
                    var area = preview.GetRootGameObjects().Single(g=>g.name == "Environment").GetComponent<TeleportationArea>();
                    var avatar = root.GetComponentInChildren<HandshakePlayerAvatar>(true);
                    var clip = Field<AnimationClip>(avatar,"walkClip");
                    var move = root.GetComponentInChildren<ContinuousMoveProvider>(true);
                    Log($"References origin={eye} ray={tpRay} provider={tp} help={ui} clip={clip} floor={area.colliders[0]}");
                    Require(eye && tpRay && tp && ui && clip && area.colliders.Count==1, "Missing serialized reference");
                    Require((tpRay.raycastMask.value & (1<<area.colliders[0].gameObject.layer))!=0, "Ray misses floor layer");
                    Require(move && move.isActiveAndEnabled && !root.GetComponentInChildren<SnapTurnProvider>(true).enabled, "Conflicting or missing move providers");
                    Require(tpRay.selectInput.inputSourceMode.ToString()=="Unused", "Duplicate select input");
                    var cfg = new SerializedObject(loc);
                    Log("Saved scene OK. Angle="+cfg.FindProperty("snapAngle").floatValue+"; left move="+move.leftHandMoveInput.inputActionReference.name);
                }
                finally {EditorSceneManager.ClosePreviewScene(preview);}
                if(EditorApplication.isPlayingOrWillChangePlaymode){Log("Existing Play session active. No simulated input sent."); return;}
                var current=SceneManager.GetActiveScene();
                if(current.path!=ScenePath || current.isDirty){Log("Leaving the active scene/edit session intact: "+current.path+" dirty="+current.isDirty);return;}
                EditorSceneManager.OpenScene(ScenePath);
                SessionState.SetBool(Running,true);
                EditorApplication.EnterPlaymode();
                return;
            }
            if(!EditorApplication.isPlaying || EditorApplication.isCompiling) return;
            if(Time.frameCount < 12 || frame==Time.frameCount) return;
            frame=Time.frameCount;
            if(!origin)
            {
                var loc=Obj.FindAnyObjectByType<CourtyardLocomotion>();
                if(!loc) return;
                origin=Field<XROrigin>(loc,"origin"); ray=Field<XRRayInteractor>(loc,"teleportRay");
                help=Field<CampusHelpMenu>(loc,"help");
                var player=Obj.FindAnyObjectByType<HandshakePlayerAvatar>();
                thigh=player.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="UpperLeg.L");
                otherThigh=player.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="UpperLeg.R");
                left=InputSystem.AddDevice<XRSimulatedController>("CourtyardTestLeft");
                right=InputSystem.AddDevice<XRSimulatedController>("CourtyardTestRight");
                InputSystem.SetDeviceUsage(left,Controls.LeftHand); InputSystem.SetDeviceUsage(right,Controls.RightHand);
                ls.isTracked=rs.isTracked=true; ls.trackingState=rs.trackingState=3;
                ls.devicePosition=new Vector3(-0.18f,1.1f,0.27f); rs.devicePosition=new Vector3(0.18f,1.1f,0.27f);
                ls.deviceRotation=rs.deviceRotation=Quaternion.Euler(28f,0f,0f);
                InputSystem.onBeforeUpdate+=Input;
                from=origin.transform.position;
                Log("Entered Play mode"); phase=0; start=EditorApplication.timeSinceStartup;
            }
            double t=EditorApplication.timeSinceStartup-start;
            switch(phase)
            {
                case 0:
                    if(t<0.8) return;
                    Log("Controller active="+ray.transform.parent.gameObject.activeInHierarchy+"; camera="+origin.Camera.transform.position+"; origin="+origin.transform.position);
                    rest=thigh.localRotation; sideRest=otherThigh.localRotation; from=origin.transform.position; ls.primary2DAxis=Vector2.up; Next(); break;
                case 1:
                    largest=Mathf.Max(largest,Quaternion.Angle(rest,thigh.localRotation));
                    both=Mathf.Max(both,Quaternion.Angle(sideRest,otherThigh.localRotation));
                    if(t<1.5) return;
                    beforeMove=Vector3.ProjectOnPlane(origin.transform.position-from,Vector3.up).magnitude;
                    Log($"Walking: {beforeMove:F3} m, leg rotation L={largest:F1} R={both:F1} deg");
                    ls.primary2DAxis=Vector2.zero; Next(); break;
                case 2:
                    if(t<0.4) return;
                    Log($"Stopped legs: L={Quaternion.Angle(rest,thigh.localRotation):F2} R={Quaternion.Angle(sideRest,otherThigh.localRotation):F2}");
                    rotation=origin.transform.rotation; rs.primary2DAxis=Vector2.right; Next(); break;
                case 3:
                    if(t<1.3) return;
                    turn=Quaternion.Angle(rotation,origin.transform.rotation);
                    Log($"Right stick held: turn={turn:F1}"); rs.primary2DAxis=Vector2.zero; Next(); break;
                case 4:
                    if(t<0.2) return;
                    rs.primary2DAxis=Vector2.left; Next(); break;
                case 5:
                    if(t<0.4) return;
                    Log($"Opposite flick: angle from starting heading={Quaternion.Angle(rotation,origin.transform.rotation):F1}");
                    rs.primary2DAxis=Vector2.zero; Next(); break;
                case 6:
                    if(t<0.25) return;
                    from=origin.Camera.transform.position; rs.trigger=1; rs=rs.WithButton(ControllerButton.TriggerButton); Next(); break;
                case 7:
                    if(t<0.8) return;
                    bool has=ray.TryGetHitInfo(out aimPoint,out _,out _,out bool valid); ray.TryGetCurrent3DRaycastHit(out var hit);
                    Log($"Trigger aim: active={ray.isActiveAndEnabled} arc={!ray.GetComponent<LineRenderer>().forceRenderingOff} hasHit={has} valid={valid} collider={hit.collider} point={aimPoint:F3}");
                    rs.trigger=0f; rs=rs.WithButton(ControllerButton.TriggerButton,false); Next(); break;
                case 8:
                    if(t<0.45) return;
                    Log($"Release: arcActive={ray.gameObject.activeSelf} travelled={Vector3.ProjectOnPlane(origin.Camera.transform.position-from,Vector3.up).magnitude:F3} m, landingOffset={Vector3.ProjectOnPlane(origin.Camera.transform.position-aimPoint,Vector3.up).magnitude:F3} m eye={origin.Camera.transform.position.y-origin.transform.position.y:F3}");
                    from=origin.Camera.transform.position; rs.primary2DAxis=Vector2.up; Next(); break;
                case 9:
                    if(t<0.6) return;
                    Log("Stick aim="+ray.isActiveAndEnabled); rs=rs.WithButton(ControllerButton.SecondaryButton); Next(); break;
                case 10:
                    if(t<0.25) return;
                    Log($"B during aim: menu={help.IsOpen} arc={ray.gameObject.activeSelf} UI rays={help.GetComponent<VRRayPointers>().enabled}");
                    rs=rs.WithButton(ControllerButton.SecondaryButton,false); rs.primary2DAxis=Vector2.zero; Next(); break;
                case 11:
                    if(t<0.3) return;
                    Log($"Help cancelled teleport: displacement={Vector3.ProjectOnPlane(origin.Camera.transform.position-from,Vector3.up).magnitude:F3} m");
                    Log("END"); Finish(); break;
            }
        }
        catch(Exception ex) {Log("FAILED "+ex); if(SessionState.GetBool(Running,false)) Finish();}
    }
    static void Next(){phase++;start=EditorApplication.timeSinceStartup;}
    static void Input()
    {
        if(InputState.currentUpdateType!=InputUpdateType.Dynamic|| left==null||right==null)return;
        InputSystem.QueueStateEvent(left,ls); InputSystem.QueueStateEvent(right,rs);
    }
    static void Finish()
    {
        InputSystem.onBeforeUpdate-=Input;
        if(left!=null && left.added) InputSystem.RemoveDevice(left); if(right!=null&&right.added) InputSystem.RemoveDevice(right);
        SessionState.SetBool(Running,false);
        EditorApplication.ExitPlaymode();
    }
}
