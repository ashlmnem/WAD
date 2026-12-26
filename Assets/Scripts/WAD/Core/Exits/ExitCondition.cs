using UnityEngine;

namespace WAD.Core
{
    /// <summary>
    /// Abstract base for a level exit condition.
    /// </summary>
    public abstract class ExitCondition : ScriptableObject
    {
        [Header("Basis")]
        public string exitLabel;
        public int targetLevelIndex;
        public bool returnsToHideout = false;

        [Header("Outro-Cutscene (optional)")]
        [Tooltip("Wird abgespielt, wenn dieser Exit ausgeloest wird - VOR einem eventuellen Szenenwechsel. " +
                 "Leer = keine Cutscene, der Exit wirkt sofort.")]
        public WAD.Cutscenes.CutsceneSequence outroCutscene;

        /// <summary> Has this exit already been triggered in this level? </summary>
        public bool HasTriggered { get; private set; }

        public abstract bool IsSatisfied(RunStateManager state);

        /// <summary>
        /// Resets the runtime state of this condition. IMPORTANT: Runtime fields
        /// in subclasses live in ScriptableObject assets that Unity persists
        /// across Play sessions in the Editor. Without this reset, the second
        /// playtest starts with the spawn point or "used" flag from the previous run,
        /// causing exits to fire immediately or never. This is called by
        /// LevelExitController when the level starts.
        /// </summary>
        public virtual void ResetState()
        {
            HasTriggered = false;
        }

        /// <summary> Called by LevelExitController AFTER the cutscene has finished. </summary>
        public virtual void OnTriggered(RunStateManager state)
        {
            HasTriggered = true;

            if (state == null) return;

            if (returnsToHideout)
            {
                state.OnExtraction();
            }
            else
            {
                state.AdvanceToLevel(targetLevelIndex);
            }
        }
    }
}