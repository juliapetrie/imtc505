using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Debug only. Put on any object in the campus scene, press Play, and read the Console.
/// It prints the scenes Unity actually has in the ACTIVE build profile, so you can see
/// whether the scene list you edited is the one being used.
/// </summary>
public class BuildSceneDump : MonoBehaviour
{
    void Start()
    {
        int count = SceneManager.sceneCountInBuildSettings;
        Debug.Log($"[BuildSceneDump] Active build has {count} scene(s):");
        for (int i = 0; i < count; i++)
            Debug.Log($"[BuildSceneDump] {i}: {SceneUtility.GetScenePathByBuildIndex(i)}");
    }
}
