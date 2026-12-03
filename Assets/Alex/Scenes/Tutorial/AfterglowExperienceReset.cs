using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Afterglow.EndRoom
{
    /// <summary>
    /// Restarts the whole Afterglow experience: clears saved progress (GameState), then reloads the first scene.
    /// Hook ResetExperience() up to a UI Button's OnClick.
    /// </summary>
    public class AfterglowExperienceReset : MonoBehaviour
    {
        [Tooltip("Build index of the scene the experience starts in (File > Build Settings).")]
        [SerializeField] private int startSceneBuildIndex = 0;

        [Tooltip("Also destroy objects marked DontDestroyOnLoad (persistent managers, audio, etc.) " +
                 "so they start fresh. Leave off if your XR rig or another system must survive scene loads.")]
        [SerializeField] private bool destroyPersistentObjects = false;

        [Tooltip("Optional pause before reloading, e.g. to let a button sound or fade finish.")]
        [SerializeField] private float delaySeconds = 0f;

        private bool isResetting;

        public void ResetExperience()
        {
            if (isResetting) return; // ignore double-presses
            isResetting = true;
            StartCoroutine(ResetRoutine());
        }

        private IEnumerator ResetRoutine()
        {
            if (delaySeconds > 0f)
                yield return new WaitForSecondsRealtime(delaySeconds);

            // Undo any global state the experience may have changed.
            Time.timeScale = 1f;
            AudioListener.pause = false;

            // Forget all progress so the campus, portals, NPCs and final board start fresh.
            GameState.Reset();
            FinalBoardReveal.ResetState();

            if (destroyPersistentObjects)
                DestroyPersistentObjects();

            SceneManager.LoadScene(startSceneBuildIndex, LoadSceneMode.Single);
        }

        private void DestroyPersistentObjects()
        {
            // The DontDestroyOnLoad scene can only be reached through an object living in it.
            var probe = new GameObject("Afterglow Reset Probe");
            DontDestroyOnLoad(probe);
            Scene persistentScene = probe.scene;

            foreach (GameObject root in persistentScene.GetRootGameObjects())
            {
                if (root == probe || root == transform.root.gameObject) continue;
                Destroy(root);
            }

            Destroy(probe);
        }
    }
}
