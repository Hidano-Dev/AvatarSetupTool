using NUnit.Framework;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    public class CaptureSelectionTests
    {
        [Test]
        public void EstimateOutputBytes_UsesSelectedDirectionsPerView()
        {
            var settings = new CaptureSettings
            {
                imageSize = CaptureSettings.MinImageSize,
                format = CaptureOutputFormat.ImagesOnly,
                fullDirectionMask = 1,
                faceDirectionMask = 0,
            };

            var oneDirection = ModelCaptureService.EstimateOutputBytes(settings);
            settings.fullDirectionMask = CaptureSettings.AllDirectionsMask;
            var allDirections = ModelCaptureService.EstimateOutputBytes(settings);

            Assert.That(allDirections, Is.EqualTo(oneDirection * 8));
        }

        [Test]
        public void EstimateCaptureSeconds_UsesSelectedDirectionsPerView()
        {
            var settings = new CaptureSettings
            {
                imageSize = CaptureSettings.MinImageSize,
                format = CaptureOutputFormat.ImagesOnly,
                fullDirectionMask = 1,
                faceDirectionMask = 0,
            };

            var oneDirection = ModelCaptureService.EstimateCaptureSeconds(settings);
            settings.fullDirectionMask = CaptureSettings.AllDirectionsMask;
            var allDirections = ModelCaptureService.EstimateCaptureSeconds(settings);

            Assert.That(allDirections, Is.EqualTo(oneDirection * 8).Within(0.000001));
        }
    }
}
