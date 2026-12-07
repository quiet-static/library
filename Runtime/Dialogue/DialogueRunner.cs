/*
 * DialogueRunner.cs
 * 
 * Runtime traversal component for DialogueTree assets.
 * 
 * This class owns dialogue flow only:
 * - Which node is active.
 * - How to advance to the next node.
 * - How to select choices.
 * - When dialogue traversal starts and ends.
 * - Which flags are set by nodes and choices.
 * 
 * It does not display UI, read player input, lock the cursor, pause gameplay,
 * move cameras, or manage scene-specific behavior.
 */

using System;
using QuietStatic.Toolkit.Cinematics;
using QuietStatic.Toolkit.Flags;
using UnityEngine;
using UnityEngine.Events;

namespace QuietStatic.Toolkit.Dialogue
{
    /// <summary>
    /// Traverses a DialogueTree at runtime and exposes progress events.
    /// </summary>
    public class DialogueRunner : MonoBehaviour, ICinematicWaitSource
    {
        /// <summary>
        /// Raised whenever any DialogueRunner starts.
        /// </summary>
        public event Action<DialogueRunner> DialogueStarted;

        /// <summary>
        /// Raised whenever any DialogueRunner changes to a new node.
        /// </summary>
        public event Action<DialogueRunner, DialogueTree.Node> NodeChanged;

        /// <summary>
        /// Raised whenever any DialogueRunner ends.
        /// </summary>
        public event Action<DialogueRunner> DialogueEnded;

        internal event Action<DialogueSession> SessionEnded;

        [Header("Dialogue")]
        [Tooltip("Dialogue tree this runner should play.")]
        [SerializeField] private DialogueTree dialogueTree;

        [Tooltip("If true, this runner starts the assigned dialogue tree when Start is called.")]
        [SerializeField] private bool playOnStart;

        [Header("Unity Events")]
        [Tooltip("Invoked when this runner starts dialogue.")]
        [SerializeField] private UnityEvent onDialogueStarted;

        [Tooltip("Invoked when this runner changes to a new node.")]
        [SerializeField] private UnityEvent onNodeChanged;

        [Tooltip("Invoked when this runner ends dialogue.")]
        [SerializeField] private UnityEvent onDialogueEnded;

        /// <summary>
        /// Gets the dialogue node currently being presented.
        /// </summary>
        public DialogueTree.Node CurrentNode { get; private set; }

        /// <summary>Gets the dialogue tree currently assigned to this runner.</summary>
        public DialogueTree Tree => dialogueTree;

        /// <summary>
        /// Gets whether this runner is currently traversing dialogue.
        /// </summary>
        public bool IsRunning => ActiveSession != null;

        internal DialogueSession ActiveSession { get; private set; }

        /// <summary>Number of choices currently visible under active flag state.</summary>
        public int AvailableChoiceCount =>
            CurrentNode?.GetAvailableChoiceIndexes().Length ?? 0;

        /// <summary>
        /// Index of the current node inside the active DialogueTree.
        /// </summary>
        private int currentNodeIndex = -1;
        private (DialogueSession Session, DialogueTree.Node Node) acceptingChoice;

        /// <summary>
        /// Starts dialogue automatically when configured to do so.
        /// </summary>
        private void Start()
        {
            if (playOnStart)
            {
                StartDialogue();
            }
        }

        /// <summary>
        /// Assigns the dialogue tree this runner should traverse.
        /// </summary>
        /// <param name="tree">Dialogue tree to assign.</param>
        public void SetTree(DialogueTree tree)
        {
            dialogueTree = tree;
        }

        /// <summary>
        /// Starts the assigned dialogue tree from its configured start node.
        /// </summary>
        public void StartDialogue()
        {
            if (dialogueTree != null && !IsRunning)
                StartDialogue(new DialogueSession(dialogueTree));
        }

        internal void StartDialogue(DialogueSession session)
        {
            ActiveSession = session;
            dialogueTree = session.Tree;

            DialogueStarted?.Invoke(this);
            if (ActiveSession != session) return;
            onDialogueStarted?.Invoke();

            if (ActiveSession == session)
                GoToNode(session.Tree.StartNodeIndex);
        }

        /// <summary>
        /// Starts dialogue through the generic cinematic wait-source contract.
        /// </summary>
        public void Play()
        {
            StartDialogue();
        }

        /// <summary>
        /// Advances from the current node using the node's default flow.
        /// </summary>
        public void Advance()
        {
            if (!IsRunning || CurrentNode == null)
            {
                return;
            }

            if (AvailableChoiceCount > 0)
            {
                return;
            }

            GoToOrEnd(CurrentNode.nextNodeIndex);
        }

        /// <summary>
        /// Selects a choice from the current node.
        /// </summary>
        /// <param name="choiceIndex">Index of the selected choice.</param>
        public void Choose(int choiceIndex)
        {
            if (!IsValidChoiceIndex(choiceIndex))
            {
                return;
            }

            DialogueSession session = ActiveSession;
            DialogueTree.Node node = CurrentNode;
            if (acceptingChoice == (session, node)) return;

            DialogueTree.Choice choice = node.choices[choiceIndex];
            var previousAcceptance = acceptingChoice;
            acceptingChoice = (session, node);
            int nextNodeIndex;
            try
            {
                SetFlags(choice.flagsToSet);
                if (ActiveSession != session || CurrentNode != node) return;

                nextNodeIndex = choice.nextNodeIndex;
                session.AcceptChoice(node, choice);
            }
            finally
            {
                acceptingChoice = previousAcceptance;
            }

            if (ActiveSession == session && CurrentNode == node)
                GoToOrEnd(nextNodeIndex);
        }

        /// <summary>Selects by visible UI index and maps back to authored choice order.</summary>
        public void ChooseAvailable(int visibleChoiceIndex)
        {
            int[] available = CurrentNode?.GetAvailableChoiceIndexes();
            if (available == null || visibleChoiceIndex < 0 || visibleChoiceIndex >= available.Length)
                return;
            Choose(available[visibleChoiceIndex]);
        }

        /// <summary>Gets labels for choices currently available.</summary>
        public string[] GetAvailableChoiceTexts()
        {
            int[] available = CurrentNode?.GetAvailableChoiceIndexes();
            if (available == null || CurrentNode?.choices == null) return Array.Empty<string>();
            string[] texts = new string[available.Length];
            for (int index = 0; index < available.Length; index++)
                texts[index] = CurrentNode.choices[available[index]]?.text ?? string.Empty;
            return texts;
        }

        /// <summary>
        /// Ends the current dialogue traversal.
        /// </summary>
        public void EndDialogue()
        {
            if (!IsRunning)
            {
                return;
            }

            DialogueSession ended = ActiveSession;
            ActiveSession = null;
            CurrentNode = null;
            currentNodeIndex = -1;

            SessionEnded?.Invoke(ended);
            DialogueEnded?.Invoke(this);
            onDialogueEnded?.Invoke();
        }

        /// <summary>
        /// Moves to the requested node index, or ends dialogue if the index is negative.
        /// </summary>
        /// <param name="nodeIndex">Node index to visit, or a negative value to end dialogue.</param>
        private void GoToOrEnd(int nodeIndex)
        {
            if (nodeIndex < 0)
            {
                EndDialogue();
                return;
            }

            GoToNode(nodeIndex);
        }

        /// <summary>
        /// Moves to a specific node in the active dialogue tree.
        /// </summary>
        /// <param name="nodeIndex">Index of the node to visit.</param>
        private void GoToNode(int nodeIndex)
        {
            DialogueSession session = ActiveSession;
            if (session == null) return;
            if (dialogueTree == null || !dialogueTree.TryGetNode(nodeIndex, out DialogueTree.Node node))
            {
                EndDialogue();
                return;
            }

            currentNodeIndex = nodeIndex;
            CurrentNode = node;
            session.HasEnteredNode = true;

            SetFlags(node.flagsToSetOnEnter);

            if (ActiveSession != session || CurrentNode != node) return;
            NodeChanged?.Invoke(this, node);
            if (ActiveSession == session && CurrentNode == node)
                onNodeChanged?.Invoke();
        }

        /// <summary>
        /// Checks whether a choice index is valid for the current node.
        /// </summary>
        /// <param name="choiceIndex">Choice index to check.</param>
        /// <returns>True if the choice exists; otherwise, false.</returns>
        private bool IsValidChoiceIndex(int choiceIndex)
        {
            return IsRunning
                && CurrentNode != null
                && CurrentNode.choices != null
                && choiceIndex >= 0
                && choiceIndex < CurrentNode.choices.Length
                && CurrentNode.choices[choiceIndex] != null
                && CurrentNode.choices[choiceIndex].IsAvailable();
        }

        /// <summary>
        /// Sets all non-empty flag ids through the global FlagManager.
        /// </summary>
        /// <param name="flagIds">Flag ids to set.</param>
        private static void SetFlags(string[] flagIds)
        {
            if (flagIds == null || FlagManager.Instance == null)
            {
                return;
            }

            foreach (string flagId in flagIds)
            {
                if (string.IsNullOrWhiteSpace(flagId))
                {
                    continue;
                }

                FlagManager.Instance.SetFlag(flagId);
            }
        }
    }
}
