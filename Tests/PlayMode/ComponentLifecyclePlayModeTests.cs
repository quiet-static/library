using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using QuietStatic.Toolkit.Flags;
using QuietStatic.Toolkit.Objectives;
using QuietStatic.Toolkit.Pause;
using QuietStatic.Toolkit.SceneFlow;
using QuietStatic.Toolkit.State;
using QuietStatic.Toolkit.UI;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace QuietStatic.Tests.PlayMode
{
    public sealed class ComponentLifecyclePlayModeTests
    {
        private readonly List<UnityEngine.Object> createdObjects = new();
        private readonly List<Scene> createdScenes = new();

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (UnityEngine.Object createdObject in createdObjects)
            {
                if (createdObject is GameObject gameObject && gameObject != null)
                {
                    gameObject.SetActive(false);
                }
            }

            for (int index = createdObjects.Count - 1; index >= 0; index--)
            {
                if (createdObjects[index] != null)
                {
                    UnityEngine.Object.Destroy(createdObjects[index]);
                }
            }

            createdObjects.Clear();
            foreach (Scene scene in createdScenes)
            {
                if (scene.isLoaded)
                {
                    yield return SceneManager.UnloadSceneAsync(scene);
                }
            }

            createdScenes.Clear();
            yield return null;
        }

        [UnityTest]
        public IEnumerator InputAndVisibilityFollowTheStateManagerAcrossAdditiveLoads()
        {
            var inputMode = Track(new GameObject("Input Mode")).AddComponent<InputModeManager>();
            var gameplayInput = Track(new GameObject("Gameplay Input")).AddComponent<CanvasGroup>();
            inputMode.RegisterGameplayInput(gameplayInput);

            var hudRoot = Track(new GameObject("HUD"));
            var objectiveRoot = Track(new GameObject("Objective"));
            var views = Track(new GameObject("Visibility Controllers"));
            views.SetActive(false);
            HudVisibilityController hud = views.AddComponent<HudVisibilityController>();
            SetField(hud, "hudRoot", hudRoot);
            ObjectiveVisibilityController objective = views.AddComponent<ObjectiveVisibilityController>();
            SetField(objective, "objectiveRoot", objectiveRoot);
            views.SetActive(true);

            Assert.That(gameplayInput.enabled, Is.False);
            Assert.That(hudRoot.activeSelf, Is.False);
            Assert.That(objectiveRoot.activeSelf, Is.False);

            Scene first = CreateSupportScene("First State Support");
            GameStateManager states = CreateInScene<GameStateManager>(first);
            states.SetState("Playing");
            Assert.That(gameplayInput.enabled, Is.True);
            Assert.That(hudRoot.activeSelf, Is.True);
            Assert.That(objectiveRoot.activeSelf, Is.True);

            yield return SceneManager.UnloadSceneAsync(first);
            Assert.That(gameplayInput.enabled, Is.False);
            Assert.That(hudRoot.activeSelf, Is.False);
            Assert.That(objectiveRoot.activeSelf, Is.False);

            Scene replacement = CreateSupportScene("Replacement State Support");
            states = CreateInScene<GameStateManager>(replacement);
            views.SetActive(false);
            states.SetState("Playing");
            Assert.That(gameplayInput.enabled, Is.True);
            Assert.That(hudRoot.activeSelf, Is.False);
            Assert.That(objectiveRoot.activeSelf, Is.False);

            views.SetActive(true);
            Assert.That(hudRoot.activeSelf, Is.True);
            Assert.That(objectiveRoot.activeSelf, Is.True);
        }

        [UnityTest]
        public IEnumerator ObjectivesCatchUpAndFollowAReplacementFlagManager()
        {
            ObjectiveDefinition definition = CreateFlagDrivenObjective();
            ObjectiveManager objectives = CreateObjectiveManager(definition);
            yield return null;
            Assert.That(objectives.ActiveObjective, Is.Null);

            Scene first = CreateSupportScene("First Flag Support");
            FlagManager flags = CreateInScene<FlagManager>(first);
            flags.SetFlag("find-key");
            Assert.That(objectives.ActiveObjective, Is.SameAs(definition));

            yield return SceneManager.UnloadSceneAsync(first);
            Assert.That(objectives.ActiveObjective, Is.SameAs(definition));

            Scene replacement = CreateSupportScene("Replacement Flag Support");
            flags = CreateInScene<FlagManager>(replacement);
            objectives.enabled = false;
            flags.SetFlag("find-key");
            flags.SetFlag("key-found");
            Assert.That(objectives.HasCompleted(definition), Is.False);

            objectives.enabled = true;
            Assert.That(objectives.HasCompleted(definition), Is.False,
                "An already completed rule must not activate a new objective.");
            flags.ClearFlag("key-found");
            Assert.That(objectives.ActiveObjective, Is.SameAs(definition));
            flags.SetFlag("key-found");
            Assert.That(objectives.HasCompleted(definition), Is.True);
            Assert.That(objectives.ActiveObjective, Is.Null);
        }

        [UnityTest]
        public IEnumerator ExplicitObjectiveRefreshUsesOneFlagSourceForBothRules()
        {
            Scene support = CreateSupportScene("Objective Flag Support");
            FlagManager globalFlags = CreateInScene<FlagManager>(support);
            globalFlags.SetFlag("key-found");

            var localOwner = Track(new GameObject("Explicit Flag Source"));
            localOwner.SetActive(false);
            FlagManager explicitFlags = localOwner.AddComponent<FlagManager>();
            explicitFlags.SetFlag("find-key");

            ObjectiveDefinition definition = CreateFlagDrivenObjective();
            ObjectiveManager objectives = CreateObjectiveManager(definition);
            objectives.RefreshObjectivesFromFlags(explicitFlags);

            Assert.That(objectives.ActiveObjective, Is.SameAs(definition));
            Assert.That(objectives.HasCompleted(definition), Is.False);
            yield return null;
        }

        [UnityTest]
        public IEnumerator PauseInputHandler_RebindsAndReleasesActionsThroughUnityLifecycle()
        {
            InputActionAsset inputAsset = Track(
                ScriptableObject.CreateInstance<InputActionAsset>());
            InputActionMap map = inputAsset.AddActionMap("UI");
            InputAction firstAction = map.AddAction("Pause First");
            InputAction secondAction = map.AddAction("Pause Second");
            InputActionReference firstReference = Track(
                InputActionReference.Create(firstAction));
            InputActionReference secondReference = Track(
                InputActionReference.Create(secondAction));
            GameObject owner = Track(new GameObject("Pause Input Lifecycle"));
            owner.SetActive(false);
            PauseInputHandler handler = owner.AddComponent<PauseInputHandler>();
            handler.SetPauseAction(firstReference);

            owner.SetActive(true);
            Assert.That(firstAction.enabled, Is.True);

            handler.SetPauseAction(secondReference);
            Assert.That(firstAction.enabled, Is.False);
            Assert.That(secondAction.enabled, Is.True);

            owner.SetActive(false);
            Assert.That(secondAction.enabled, Is.False);
            yield return null;
        }

        [UnityTest]
        public IEnumerator SceneTransitionHandler_DisabledRequestDefersItsResultUntilEnabled()
        {
            SceneFlowMap map = Track(
                ScriptableObject.CreateInstance<SceneFlowMap>());
            SceneFlowMap.Connection connection = new();
            SetField(connection, "id", "route.disabled");
            SetField(connection, "fromScene", new SceneReference(string.Empty));
            SetField(connection, "toScene", new SceneReference("DeferredDestination"));
            SetField(map, "connections", new[] { connection });

            SceneFlowRequestChannel channel = Track(
                ScriptableObject.CreateInstance<SceneFlowRequestChannel>());
            SceneTransitionRequest submittedRequest = null;
            channel.CommandRequested += command =>
                submittedRequest = command.Transition;

            GameObject owner = Track(new GameObject("Scene Transition Lifecycle"));
            owner.SetActive(false);
            SceneTransitionHandler handler =
                owner.AddComponent<SceneTransitionHandler>();
            UnityEvent failed = new();
            int failedCount = 0;
            failed.AddListener(() => failedCount++);
            SetField(handler, "sceneFlowMap", map);
            SetField(handler, "connectionId", "route.disabled");
            SetField(handler, "requestChannel", channel);
            SetField(handler, "onTransitionFailed", failed);
            var results = new List<SceneTransitionResult>();
            handler.TransitionFinished += results.Add;
            owner.SetActive(true);

            Assert.That(handler.TryTransition(), Is.True);
            owner.SetActive(false);
            SceneTransitionResult ownFailure = SceneTransitionResult.Failed(
                "DeferredDestination",
                SceneTransitionFailure.LoadFailed,
                "Deferred failure",
                submittedRequest);
            PublishResult(channel, ownFailure);

            Assert.That(handler.IsTransitionPending, Is.False);
            Assert.That(results, Is.Empty);
            Assert.That(failedCount, Is.Zero);

            owner.SetActive(true);
            Assert.That(results, Is.EqualTo(new[] { ownFailure }));
            Assert.That(failedCount, Is.EqualTo(1));
            yield return null;
        }

        private static void PublishResult(
            SceneFlowRequestChannel channel,
            SceneTransitionResult result)
        {
            MethodInfo publish = typeof(SceneFlowRequestChannel).GetMethod(
                "PublishTransitionResult",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(publish, Is.Not.Null);
            publish.Invoke(channel, new object[] { result });
        }

        private static void SetField(object target, string name, object value)
        {
            FieldInfo field = target.GetType().GetField(
                name,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, $"Missing field '{name}'.");
            field.SetValue(target, value);
        }

        private Scene CreateSupportScene(string name)
        {
            Scene scene = SceneManager.CreateScene(name);
            createdScenes.Add(scene);
            return scene;
        }

        private T CreateInScene<T>(Scene scene) where T : Component
        {
            GameObject owner = Track(new GameObject(typeof(T).Name));
            SceneManager.MoveGameObjectToScene(owner, scene);
            return owner.AddComponent<T>();
        }

        private ObjectiveDefinition CreateFlagDrivenObjective()
        {
            ObjectiveDefinition definition = Track(ScriptableObject.CreateInstance<ObjectiveDefinition>());
            SetField(definition, "id", "key-objective");
            SetField(definition, "activationRequirement", new FlagRequirement(FlagRequirementMode.All, new[] { "find-key" }));
            SetField(definition, "completionRequirement", new FlagRequirement(FlagRequirementMode.All, new[] { "key-found" }));
            return definition;
        }

        private ObjectiveManager CreateObjectiveManager(ObjectiveDefinition definition)
        {
            ObjectiveDatabase database = Track(ScriptableObject.CreateInstance<ObjectiveDatabase>());
            SetField(database, "objectives", new[] { definition });
            GameObject owner = Track(new GameObject("Objectives"));
            owner.SetActive(false);
            ObjectiveManager objectives = owner.AddComponent<ObjectiveManager>();
            SetField(objectives, "database", database);
            owner.SetActive(true);
            return objectives;
        }

        private T Track<T>(T value) where T : UnityEngine.Object
        {
            createdObjects.Add(value);
            return value;
        }
    }
}
