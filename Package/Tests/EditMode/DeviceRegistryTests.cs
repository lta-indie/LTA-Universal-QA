using System.IO;
using NUnit.Framework;

namespace LTA.UniversalQA
{
    public sealed class DeviceRegistryTests
    {
        [Test]
        public void MapsOrientedSafeAreaAndCutoutToViewport()
        {
            var profile = new DeviceRegistry.Profile { model = "Registry fixture" };
            var screen = new DeviceRegistry.ScreenSpec { width = 600, height = 1200 };
            var orientation = new DeviceRegistry.OrientationSpec
            {
                orientation = 3,
                safeArea = new DeviceRegistry.BoundsSpec { x = 100, y = 20, width = 1100, height = 580 },
                cutouts = new[] { new DeviceRegistry.BoundsSpec { x = 0, y = 270, width = 100, height = 60 } }
            };
            var viewport = DeviceRegistry.Viewport(profile, screen, orientation);
            Assert.That((viewport.width, viewport.height), Is.EqualTo((1200, 600)));
            Assert.That((viewport.left, viewport.bottom, viewport.top), Is.EqualTo((100, 20, 0)));
            Assert.That(viewport.cutouts[0].width, Is.EqualTo(100));
            orientation.cutouts[0].x = -1;
            Assert.Throws<InvalidDataException>(() => DeviceRegistry.Viewport(profile, screen, orientation));
        }
    }
}
