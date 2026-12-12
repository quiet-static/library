using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace QuietStatic.Tests.EditMode
{
    public sealed class SettingsManagerTests
    {
        private GameObject managerObject;
        private SettingsManager manager;

        [SetUp]
        public void SetUp()
        {
            managerObject = new GameObject("Settings Manager");
            manager = managerObject.AddComponent<SettingsManager>();
            InvokeLifecycle("Awake");
        }

        [TearDown]
        public void TearDown()
        {
            if (managerObject != null)
            {
                InvokeLifecycle("OnDestroy");
                UnityEngine.Object.DestroyImmediate(managerObject);
            }

            PlayerPrefs.DeleteKey("Settings_MouseSensitivity");
            PlayerPrefs.DeleteKey("Settings_VSync");
        }

        [Test]
        public void SetMouseSensitivity_UpdatesValueAndPublishesSettingId()
        {
            GameSettingId? reported = null;
            void Handle(GameSettingId setting) => reported = setting;
            manager.SettingChanged += Handle;
            try
            {
                manager.SetMouseSensitivity(0.75f);

                Assert.That(manager.MouseSensitivity, Is.EqualTo(0.75f));
                Assert.That(reported, Is.EqualTo(GameSettingId.MouseSensitivity));
            }
            finally
            {
                manager.SettingChanged -= Handle;
            }
        }

        [Test]
        public void AccessibilitySetter_UpdatesValueAndPublishesSettingId()
        {
            GameSettingId? reported = null;
            void Handle(GameSettingId setting) => reported = setting;
            manager.SettingChanged += Handle;
            try
            {
                manager.SetReducedFlashing(true);
                Assert.That(manager.ReducedFlashingEnabled, Is.True);
                Assert.That(reported, Is.EqualTo(GameSettingId.ReducedFlashing));
            }
            finally
            {
                manager.SettingChanged -= Handle;
                PlayerPrefs.DeleteKey("Settings_ReducedFlashing");
            }
        }

        [Test]
        public void InteractionModeSetter_PersistsTogglePreference()
        {
            manager.SetInteractionInputMode((int)InteractionInputMode.Toggle);
            Assert.That(manager.InteractionMode, Is.EqualTo(InteractionInputMode.Toggle));
            Assert.That(PlayerPrefs.GetInt("Settings_InteractionInputMode"), Is.EqualTo(1));
            PlayerPrefs.DeleteKey("Settings_InteractionInputMode");
        }

        [Test]
        public void DestroyingManager_ClearsSingletonInstance()
        {
            Assert.That(SettingsManager.Instance, Is.SameAs(manager));

            InvokeLifecycle("OnDestroy");
            UnityEngine.Object.DestroyImmediate(managerObject);
            managerObject = null;

            Assert.That(SettingsManager.Instance, Is.Null);
        }

        [Test]
        public void Start_WithNoUiReferences_LoadsSettingsWithoutThrowing()
        {
            PlayerPrefs.SetFloat("Settings_MouseSensitivity", 0.65f);
            PlayerPrefs.SetInt(
                "Settings_VSync",
                QualitySettings.vSyncCount > 0 ? 1 : 0
            );
            typeof(SettingsManager)
                .GetField(
                    "resolutionOptions",
                    BindingFlags.Instance | BindingFlags.NonPublic
                )
                .SetValue(
                    manager,
                    Array.Empty<SettingsManager.ResolutionOption>()
                );
            bool loaded = false;
            manager.SettingsLoaded += () => loaded = true;
            Assert.DoesNotThrow(() => InvokeLifecycle("Start"));
            Assert.That(manager.MouseSensitivity, Is.EqualTo(0.65f));
            Assert.That(loaded, Is.True);
        }

        [Test]
        public void Start_AppliesSavedBrightnessToTheUsableProfileAndLeavesSharedAssetsIntact()
        {
            const string brightnessKey = "Settings_Brightness";
            bool hadBrightness = PlayerPrefs.HasKey(brightnessKey);
            float previousBrightness = PlayerPrefs.GetFloat(brightnessKey);
            var targetObject = new GameObject("Brightness volume");
            var unrelatedProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            var sharedProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            Volume unrelated = managerObject.AddComponent<Volume>();
            Volume target = targetObject.AddComponent<Volume>();
            ColorAdjustments shared = sharedProfile.Add<ColorAdjustments>();
            shared.postExposure.value = -0.5f;
            target.isGlobal = true;
            target.sharedProfile = sharedProfile;
            unrelated.sharedProfile = unrelatedProfile;

            try
            {
                PlayerPrefs.SetFloat(brightnessKey, 0.75f);
                InvokeLifecycle("Start");

                Assert.That(unrelated.HasInstantiatedProfile(), Is.False);
                Assert.That(target.HasInstantiatedProfile(), Is.True);
                Assert.That(target.profile.TryGet(out ColorAdjustments applied), Is.True);
                Assert.That(applied.postExposure.overrideState, Is.True);
                Assert.That(applied.postExposure.value, Is.EqualTo(0.75f));
                Assert.That(shared.postExposure.value, Is.EqualTo(-0.5f));
            }
            finally
            {
                if (target.HasInstantiatedProfile())
                {
                    VolumeProfile runtimeProfile = target.profile;
                    foreach (VolumeComponent component in runtimeProfile.components)
                        UnityEngine.Object.DestroyImmediate(component);
                    UnityEngine.Object.DestroyImmediate(runtimeProfile);
                }
                UnityEngine.Object.DestroyImmediate(targetObject);
                UnityEngine.Object.DestroyImmediate(shared);
                UnityEngine.Object.DestroyImmediate(sharedProfile);
                UnityEngine.Object.DestroyImmediate(unrelatedProfile);
                if (hadBrightness) PlayerPrefs.SetFloat(brightnessKey, previousBrightness);
                else PlayerPrefs.DeleteKey(brightnessKey);
            }
        }

        private void InvokeLifecycle(string methodName)
        {
            typeof(SettingsManager)
                .GetMethod(
                    methodName,
                    BindingFlags.Instance | BindingFlags.NonPublic
                )
                .Invoke(manager, null);
        }
    }
}
