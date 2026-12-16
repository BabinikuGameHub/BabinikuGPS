using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

namespace BabinikuGPS.Tests.EditMode
{
    public class PrivacyManifestTests
    {
        private const string ManifestPath = "Assets/Plugins/Android/LauncherManifest.xml";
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
        public void LauncherManifestKeepsUnityDefaults()
        {
            XElement root = XDocument.Load(ManifestPath).Root;
            Assert.AreEqual("preferExternal", (string)root.Attribute(Android + "installLocation"));
            XElement app = root.Element("application");
            Assert.AreEqual("@string/app_name", (string)app.Attribute(Android + "label"));
            Assert.AreEqual("@mipmap/app_icon", (string)app.Attribute(Android + "icon"));
        }
    }
}
