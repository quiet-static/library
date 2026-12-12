using QuietStatic.Toolkit.State;
using UnityEngine;

namespace QuietStatic.Toolkit.Objectives
{
    /// <summary>
    /// Shows or hides an objective UI object based on configured game states.
    /// </summary>
    /// <remarks>Keep the controller on an object that stays enabled when the target is hidden.</remarks>
    public class ObjectiveVisibilityController : MonoBehaviour
    {
        [Header("UI Target")]
        [Tooltip("Root object containing the objective UI.")]
        [SerializeField] private GameObject objectiveRoot;

        [Header("Visibility Rules")]
        [Tooltip("States where the objective UI should be visible.")]
        [GameStateId]
        [SerializeField]
        private string[] visibleStates =
        {
            "Playing"
        };

        private void Reset()
        {
            objectiveRoot = gameObject;
        }

        private GameStateManager observedGameState;

        private void OnEnable()
        {
            GameStateManager.ActiveInstanceChanged += HandleStateSourceChanged;
            HandleStateSourceChanged(GameStateManager.Instance);
        }

        private void OnDisable()
        {
            GameStateManager.ActiveInstanceChanged -= HandleStateSourceChanged;
            GameStateManager.BindStateObserver(ref observedGameState, null, HandleGameStateChanged);
        }

        private void HandleStateSourceChanged(GameStateManager source)
        {
            GameStateManager.BindStateObserver(ref observedGameState, source, HandleGameStateChanged);
            RefreshVisibility();
        }

        /// <summary>
        /// Rechecks objective visibility using the current game state.
        /// </summary>
        public void RefreshVisibility()
        {
            if (GameStateManager.Instance == null)
            {
                SetVisible(false);
                return;
            }

            SetVisibleForState(GameStateManager.Instance.CurrentState);
        }

        /// <summary>
        /// Forces the objective UI visible or hidden.
        /// </summary>
        public void SetVisible(bool visible)
        {
            if (objectiveRoot != null)
            {
                objectiveRoot.SetActive(visible);
            }
        }

        private void HandleGameStateChanged(
            string previousState,
            string newState
        )
        {
            SetVisibleForState(newState);
        }

        private void SetVisibleForState(string state)
        {
            if (visibleStates == null)
            {
                SetVisible(false);
                return;
            }

            foreach (string visibleState in visibleStates)
            {
                if (state == visibleState?.Trim())
                {
                    SetVisible(true);
                    return;
                }
            }

            SetVisible(false);
        }
    }
}
