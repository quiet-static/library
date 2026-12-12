using System;
using System.Collections.Generic;
using System.Linq;
using QuietStatic.Toolkit.Core;
using UnityEngine;
using UnityEngine.Events;

namespace QuietStatic.Toolkit.Flags
{
    /// <summary>
    /// Stores Boolean and typed progression state from explicitly assigned flag catalogs.
    /// Retains arbitrary Boolean IDs when no catalog is assigned.
    /// </summary>
    public partial class FlagManager : ToolkitSingleton<FlagManager>
    {
        [Serializable]
        public class StringUnityEvent : UnityEvent<string>
        {
        }

        /// <summary>
        /// Describes a flag that is automatically set after all required flags are active.
        /// </summary>
        [Serializable]
        public class FlagDependency
        {
            [Tooltip("Flag automatically set when every required flag is active.")]
            [FlagId]
            [SerializeField] private string resultFlag;

            [Tooltip("All of these flags must be active before Result Flag is set.")]
            [FlagId]
            [SerializeField] private string[] requiredFlags;

            /// <summary>Gets the flag set after all requirements become active.</summary>
            public string ResultFlag => resultFlag;

            /// <summary>Gets the flags required by this dependency.</summary>
            public IReadOnlyList<string> RequiredFlags => requiredFlags;
        }

        [Header("Database")]
        [Tooltip("Legacy primary catalog. Combined with Additional Flag Databases; assigned catalogs restrict valid IDs.")]
        [SerializeField] private FlagDatabase flagDatabase;

        [Tooltip("Additional catalogs available to this manager. IDs must be unique across all assigned catalogs.")]
        [SerializeField] private FlagDatabase[] additionalFlagDatabases;

        [Header("Starting State")]
        [Tooltip("Flags that should already be active when this flag set initializes.")]
        [FlagId]
        [SerializeField] private string[] startingFlags;

        [Header("Dependencies")]
        [Tooltip("Optional rules that automatically set a result flag once all required flags are active.")]
        [SerializeField] private FlagDependency[] dependencies;

        [Header("Unity Events")]
        [Tooltip("Invoked when a new flag is set. The argument is the flag ID.")]
        [SerializeField] private StringUnityEvent onFlagSet;

        [Tooltip("Invoked when a flag is removed. The argument is the flag ID.")]
        [SerializeField] private StringUnityEvent onFlagCleared;

        /// <summary>
        /// Raised when a new flag is successfully added.
        /// </summary>
        public event Action<string> FlagSet;

        /// <summary>
        /// Raised when an active flag is removed.
        /// </summary>
        public event Action<string> FlagCleared;

        /// <summary>
        /// Raised whenever the active flag collection changes.
        /// </summary>
        public event Action FlagsChanged;

        /// <summary>Notifies toolkit observers when the initialized flag source is installed or removed.</summary>
        internal static event Action<FlagManager> ActiveInstanceChanged;

        /// <summary>
        /// Stores currently active runtime flag IDs.
        /// </summary>
        private readonly HashSet<string> activeFlags = new();

        /// <summary>
        /// Prevents dependency evaluation from recursively restarting itself.
        /// </summary>
        private bool isApplyingDependencies;

        /// <summary>
        /// Gets the assigned database, if one exists.
        /// </summary>
        public FlagDatabase Database => flagDatabase;

        /// <summary>
        /// Gets all currently active flags.
        /// </summary>
        public IReadOnlyCollection<string> ActiveFlags => activeFlags;

        protected override void Awake()
        {
            base.Awake();

            if (Instance != this)
            {
                return;
            }

            CacheDatabaseFlags();

            if (startingFlags != null)
            {
                foreach (string flagId in startingFlags)
                {
                    AddFlagSilently(flagId);
                }
            }

            ApplyDependencies();
            ActiveInstanceChanged?.Invoke(this);
        }

        /// <inheritdoc />
        protected override void OnDestroy()
        {
            bool wasActive = Instance == this;
            base.OnDestroy();
            if (wasActive)
            {
                ActiveInstanceChanged?.Invoke(null);
            }
        }

        /// <summary>
        /// Returns whether the database contains a flag ID.
        /// When no database is assigned, any non-empty ID is considered valid.
        /// </summary>
        public bool IsKnownFlag(string flagId)
        {
            if (string.IsNullOrWhiteSpace(flagId))
            {
                return false;
            }

            if (definitions.ContainsKey(flagId.Trim()))
            {
                return true;
            }

            // An assigned catalog restricts flags even when it contains no definitions.
            // Inspect the configured references without enumerating the LINQ catalog view.
            if (flagDatabase != null)
            {
                return false;
            }

            if (additionalFlagDatabases != null)
            {
                foreach (FlagDatabase database in additionalFlagDatabases)
                {
                    if (database != null)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// Checks whether a specific flag is currently active.
        /// </summary>
        public bool HasFlag(string flagId)
        {
            return !string.IsNullOrWhiteSpace(flagId) &&
                   IsBooleanFlag(flagId.Trim()) && activeFlags.Contains(flagId.Trim());
        }

        /// <summary>
        /// Checks whether every valid flag in a collection is active.
        /// </summary>
        public bool HasAll(IEnumerable<string> flagIds)
        {
            if (flagIds == null)
            {
                return true;
            }

            return flagIds
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .All(HasFlag);
        }

        /// <summary>
        /// Checks whether at least one valid flag in a collection is active.
        /// </summary>
        public bool HasAny(IEnumerable<string> flagIds)
        {
            if (flagIds == null)
            {
                return false;
            }

            return flagIds
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Any(HasFlag);
        }

        /// <summary>
        /// Activates a known flag and notifies listeners.
        /// </summary>
        public void SetFlag(string flagId)
        {
            if (!AddFlagSilently(flagId))
            {
                return;
            }

            RaiseFlagSetEvents(flagId.Trim());
            ApplyDependencies();
        }

        /// <summary>
        /// Removes an active known flag and notifies listeners.
        /// </summary>
        public void ClearFlag(string flagId)
        {
            if (string.IsNullOrWhiteSpace(flagId))
            {
                return;
            }

            string normalizedFlagId = flagId.Trim();

            if (!IsKnownFlag(normalizedFlagId))
            {
                GameLogger.Warning(
                    "ClearFlag",
                    this,
                    $"[{nameof(FlagManager)}] Cannot clear unknown flag '{normalizedFlagId}'. " +
                    $"Add it to the assigned {nameof(FlagDatabase)} first."
                );

                return;
            }

            if (!IsBooleanFlag(normalizedFlagId) || !activeFlags.Remove(normalizedFlagId))
            {
                return;
            }

            ValueChanged?.Invoke(normalizedFlagId, FlagValue.From(false));
            FlagCleared?.Invoke(normalizedFlagId);
            onFlagCleared?.Invoke(normalizedFlagId);
            FlagsChanged?.Invoke();
        }

        /// <summary>
        /// Removes every active flag.
        /// </summary>
        public void ClearAllFlags()
        {
            if (activeFlags.Count == 0 && typedValues.Count == 0)
            {
                return;
            }

            activeFlags.Clear();
            typedValues.Clear();
            FlagsChanged?.Invoke();
        }

        /// <summary>
        /// Replaces the active flag collection with restored save data.
        /// </summary>
        /// <param name="flagIds">Flag IDs captured in a save snapshot.</param>
        /// <remarks>
        /// Unknown IDs are ignored through the normal database validation path.
        /// One collection-changed notification is raised after dependencies are applied.
        /// </remarks>
        public void RestoreFlags(IEnumerable<string> flagIds)
        {
            activeFlags.Clear();
            typedValues.Clear();

            if (flagIds != null)
            {
                foreach (string flagId in flagIds)
                {
                    AddFlagSilently(flagId);
                }
            }

            ApplyDependencies();
            FlagsChanged?.Invoke();
        }

        /// <summary>
        /// Caches globally unique IDs and typed definitions from every assigned catalog.
        /// </summary>
        private void CacheDatabaseFlags()
        {
            definitions.Clear();
            foreach (FlagDatabase database in Databases)
            {
                foreach (FlagDatabase.FlagDefinition definition in database.Flags ?? Array.Empty<FlagDatabase.FlagDefinition>())
                {
                    if (definition == null || string.IsNullOrWhiteSpace(definition.id))
                    {
                        continue;
                    }

                    string normalizedId = definition.id.Trim();
                    if (definitions.ContainsKey(normalizedId))
                    {
                        throw new InvalidOperationException($"Duplicate flag ID '{normalizedId}' across assigned catalogs.");
                    }

                    if (!Enum.IsDefined(typeof(FlagValueType), definition.valueType) || !definition.DefaultValue.IsValid)
                    {
                        throw new InvalidOperationException($"Invalid type or default for flag '{normalizedId}'.");
                    }

                    definitions.Add(normalizedId, definition);
                }
            }
        }

        /// <summary>
        /// Evaluates dependency rules until no additional result flags can be set.
        /// </summary>
        private void ApplyDependencies()
        {
            if (isApplyingDependencies || dependencies == null || dependencies.Length == 0)
            {
                return;
            }

            isApplyingDependencies = true;

            try
            {
                bool addedFlag;

                do
                {
                    addedFlag = false;

                    foreach (FlagDependency dependency in dependencies)
                    {
                        if (dependency == null ||
                            string.IsNullOrWhiteSpace(dependency.ResultFlag) ||
                            HasFlag(dependency.ResultFlag) ||
                            dependency.RequiredFlags == null ||
                            dependency.RequiredFlags.Count == 0 ||
                            !HasAll(dependency.RequiredFlags))
                        {
                            continue;
                        }

                        if (!AddFlagSilently(dependency.ResultFlag))
                        {
                            continue;
                        }

                        RaiseFlagSetEvents(dependency.ResultFlag.Trim());
                        addedFlag = true;
                    }
                }
                while (addedFlag);
            }
            finally
            {
                isApplyingDependencies = false;
            }
        }

        /// <summary>
        /// Adds a valid flag without triggering events.
        /// </summary>
        private bool AddFlagSilently(string flagId)
        {
            if (string.IsNullOrWhiteSpace(flagId))
            {
                return false;
            }

            string normalizedFlagId = flagId.Trim();

            if (!IsKnownFlag(normalizedFlagId))
            {
                GameLogger.Warning(
                    "AddFlagSilently",
                    this,
                    $"[{nameof(FlagManager)}] Cannot set unknown flag '{normalizedFlagId}'. " +
                    $"Add it to the assigned {nameof(FlagDatabase)} first."
                );

                return false;
            }

            if (!IsBooleanFlag(normalizedFlagId)) return false;
            return activeFlags.Add(normalizedFlagId);
        }

        /// <summary>
        /// Invokes all events associated with activating a flag.
        /// </summary>
        private void RaiseFlagSetEvents(string flagId)
        {
            ValueChanged?.Invoke(flagId, FlagValue.From(true));
            FlagSet?.Invoke(flagId);
            onFlagSet?.Invoke(flagId);
            FlagsChanged?.Invoke();
        }
    }
}
