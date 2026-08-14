using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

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

        // 旧「出力形式」の列挙値 (0=画像のみ, 1=PNG+MP4, 2=PNG+GIF, 3=PNG+ProRes)
        [TestCase(0, true, false, CaptureVideoFormat.Mp4)]
        [TestCase(1, true, true, CaptureVideoFormat.Mp4)]
        [TestCase(2, true, true, CaptureVideoFormat.Gif)]
        [TestCase(3, true, true, CaptureVideoFormat.ProRes422)]
        public void LegacyJson_MigratesOutputFormatToExportToggles(
            int legacyFormat, bool expectedStills, bool expectedVideo, CaptureVideoFormat expectedFormat)
        {
            EditorPrefs.SetString(SettingsPrefsKey, "{\"format\":" + legacyFormat + ",\"imageSize\":2048}");

            var settings = GetSettings(new CaptureSectionView());

            Assert.That(settings.exportStillImages, Is.EqualTo(expectedStills));
            Assert.That(settings.exportVideo, Is.EqualTo(expectedVideo));
            if (expectedVideo)
            {
                Assert.That(settings.videoFormat, Is.EqualTo(expectedFormat));
            }

            Assert.That(settings.videoSize, Is.EqualTo(1024), "動画解像度は旧仕様どおり PNG の 1/2 へ移行すること");
        }

        [Test]
        public void NewJson_KeepsExportTogglesWithoutMigration()
        {
            var source = new CaptureSettings
            {
                exportStillImages = false,
                exportVideo = true,
                videoFormat = CaptureVideoFormat.Gif,
                imageSize = 2048,
                videoSize = 2048,
            };
            EditorPrefs.SetString(SettingsPrefsKey, EditorJsonUtility.ToJson(source));

            var settings = GetSettings(new CaptureSectionView());

            Assert.That(settings.exportStillImages, Is.False);
            Assert.That(settings.exportVideo, Is.True);
            Assert.That(settings.videoFormat, Is.EqualTo(CaptureVideoFormat.Gif));
            Assert.That(settings.videoSize, Is.EqualTo(2048), "移行を通らず保存値がそのまま残ること");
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

        [Test]
        public void EmptyCaptureRange_ReturnsValidationError()
        {
            EditorPrefs.DeleteKey(SettingsPrefsKey);
            var view = new CaptureSectionView();
            var settings = GetSettings(view);
            settings.fullDirectionMask = 0;
            settings.faceDirectionMask = 0;

            var method = typeof(CaptureSectionView).GetMethod(
                "ValidationError", BindingFlags.Instance | BindingFlags.NonPublic);
            var error = (string)method.Invoke(view, new object[] { new GameObject("CaptureValidationTarget") });

            Assert.That(error, Does.Contain("1"));
            UnityEngine.Object.DestroyImmediate(GameObject.Find("CaptureValidationTarget"));
        }

        private static CaptureSettings GetSettings(CaptureSectionView view)
        {
            var field = typeof(CaptureSectionView).GetField(
                "settings", BindingFlags.Instance | BindingFlags.NonPublic);
            return (CaptureSettings)field.GetValue(view);
        }
    }
}
