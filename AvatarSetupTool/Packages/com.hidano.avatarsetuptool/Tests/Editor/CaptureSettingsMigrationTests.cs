using System.Reflection;
using NUnit.Framework;
using UnityEditor;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    public sealed class CaptureSettingsMigrationTests
    {
        private const string SettingsPrefsKey = "Hidano.AvatarSetupTool.ModelCapture.Settings";
        private string originalJson;

        [SetUp]
        public void SetUp()
        {
            originalJson = EditorPrefs.GetString(SettingsPrefsKey, null);
        }

        [TearDown]
        public void TearDown()
        {
            if (originalJson == null)
            {
                EditorPrefs.DeleteKey(SettingsPrefsKey);
            }
            else
            {
                EditorPrefs.SetString(SettingsPrefsKey, originalJson);
            }
        }

        [TestCase(CaptureViewMode.FullOnly, CaptureSettings.AllDirectionsMask, 0)]
        [TestCase(CaptureViewMode.FaceOnly, 0, CaptureSettings.AllDirectionsMask)]
        [TestCase(CaptureViewMode.Both, CaptureSettings.AllDirectionsMask, CaptureSettings.AllDirectionsMask)]
        public void LegacyJson_MigratesViewModeToDirectionMasks(
            CaptureViewMode viewMode, int expectedFull, int expectedFace)
        {
            var legacy = new CaptureSettings { viewMode = viewMode };
            EditorPrefs.SetString(SettingsPrefsKey, "{\"viewMode\":" + (int)viewMode + "}");

            var view = new CaptureSectionView();
            var settings = GetSettings(view);

            Assert.That(settings.fullDirectionMask, Is.EqualTo(expectedFull));
            Assert.That(settings.faceDirectionMask, Is.EqualTo(expectedFace));
        }

        [Test]
        public void NewJson_RoundTripsMasksAndNormalizesOutOfRangeBits()
        {
            var source = new CaptureSettings { fullDirectionMask = 0x101, faceDirectionMask = -2 };
            EditorPrefs.SetString(SettingsPrefsKey, EditorJsonUtility.ToJson(source));

            var view = new CaptureSectionView();
            var settings = GetSettings(view);

            Assert.That(settings.fullDirectionMask, Is.EqualTo(1));
            Assert.That(settings.faceDirectionMask, Is.EqualTo(254));
            Assert.That(settings.SelectedDirectionCount(false), Is.EqualTo(1));
            Assert.That(settings.SelectedDirectionCount(true), Is.EqualTo(7));
            Assert.That(settings.IsDirectionSelected(false, 0), Is.True);
            Assert.That(settings.IsDirectionSelected(false, 1), Is.False);
            Assert.That(settings.IsDirectionSelected(false, 8), Is.False);
            Assert.That(settings.ViewCount, Is.EqualTo(2));
        }

        private static CaptureSettings GetSettings(CaptureSectionView view)
        {
            var field = typeof(CaptureSectionView).GetField(
                "settings", BindingFlags.Instance | BindingFlags.NonPublic);
            return (CaptureSettings)field.GetValue(view);
        }
    }
}
