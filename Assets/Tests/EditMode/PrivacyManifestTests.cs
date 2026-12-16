using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

namespace BabinikuGPS.Tests.EditMode
{
    public class PrivacyManifestTests
    {
        private const string ManifestPath = "Assets/Plugins/Android/BabinikuPrivacy.androidlib/AndroidManifest.xml";
        private static readonly XNamespace Android = "http://schemas.android.com/apk/res/android";
        private static readonly XNamespace Tools = "http://schemas.android.com/tools";

        private static XElement Application()
        {
            Assert.IsTrue(File.Exists(ManifestPath), "Missing " + ManifestPath);
            return XDocument.Load(ManifestPath).Root.Element("application");
        }

        [Test]
        public void PrivacyManifest_RemovesMapboxInitProviderAndCrashReporterService()
        {
            XElement app = Application();
            XElement provider = app.Elements("provider").Single(e => (string)e.Attribute(Android + "name") == "com.mapbox.android.telemetry.provider.MapboxTelemetryInitProvider");
            Assert.AreEqual("${applicationId}.mapboxtelemetryinitprovider", (string)provider.Attribute(Android + "authorities"));
            Assert.AreEqual("remove", (string)provider.Attribute(Tools + "node"));

            XElement service = app.Elements("service").Single(e => (string)e.Attribute(Android + "name") == "com.mapbox.android.telemetry.crash.CrashReporterJobIntentService");
            Assert.AreEqual("remove", (string)service.Attribute(Tools + "node"));
        }

        [Test]
        public void PrivacyAndroidLibIsAnAndroidLibrary()
        {
            Assert.IsTrue(File.Exists("Assets/Plugins/Android/BabinikuPrivacy.androidlib/project.properties"));
            StringAssert.Contains("android.library=true", File.ReadAllText("Assets/Plugins/Android/BabinikuPrivacy.androidlib/project.properties"));
        }
    }
}
