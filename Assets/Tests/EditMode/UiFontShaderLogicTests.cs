using BabinikuGPS.Core;
using NUnit.Framework;

namespace BabinikuGPS.Tests.EditMode
{
    [TestFixture]
    public class UiFontShaderLogicTests
    {
        [Test]
        public void ShouldIsolateForOverlayUi_StockSdfShaders_ReturnsTrue()
        {
            Assert.IsTrue(UiFontShaderLogic.ShouldIsolateForOverlayUi(UiFontShaderLogic.StockFullSdfShaderName));
            Assert.IsTrue(UiFontShaderLogic.ShouldIsolateForOverlayUi(UiFontShaderLogic.StockMobileSdfShaderName));
            Assert.IsTrue(UiFontShaderLogic.ShouldIsolateForOverlayUi(UiFontShaderLogic.UiOverlaySdfShaderName));
        }

        [Test]
        public void ShouldIsolateForOverlayUi_3dOverlayOrNull_ReturnsFalse()
        {
            Assert.IsFalse(UiFontShaderLogic.ShouldIsolateForOverlayUi(UiFontShaderLogic.StockOverlaySdfShaderName));
            Assert.IsFalse(UiFontShaderLogic.ShouldIsolateForOverlayUi("TextMeshPro/Mobile/Distance Field Overlay"));
            Assert.IsFalse(UiFontShaderLogic.ShouldIsolateForOverlayUi(null));
            Assert.IsFalse(UiFontShaderLogic.ShouldIsolateForOverlayUi(""));
        }

        [Test]
        public void IsZTestPoisoned_LessEqualOrUnexpectedValue_ReturnsTrue()
        {
            // CompareFunction.LessEqual == 4 is stamped by TMPro.TextMeshPro.LoadFontAsset (TMPro_Private.cs:502,521)
            Assert.IsTrue(UiFontShaderLogic.IsZTestPoisoned(4f));
            Assert.IsTrue(UiFontShaderLogic.IsZTestPoisoned(2f));
        }

        [Test]
        public void IsZTestPoisoned_UnsetDisabledOrAlways_ReturnsFalse()
        {
            Assert.IsFalse(UiFontShaderLogic.IsZTestPoisoned(-1f));
            Assert.IsFalse(UiFontShaderLogic.IsZTestPoisoned(0f));
            Assert.IsFalse(UiFontShaderLogic.IsZTestPoisoned(8f));
        }

        [Test]
        public void IsScreenParamsStale_MismatchExceedingTolerance_ReturnsTrue()
        {
            Assert.IsFalse(UiFontShaderLogic.IsScreenParamsStale(1080f, 2520f, 1080, 2520));
            Assert.IsFalse(UiFontShaderLogic.IsScreenParamsStale(1080.2f, 2519.8f, 1080, 2520));
            Assert.IsTrue(UiFontShaderLogic.IsScreenParamsStale(540f, 1260f, 1080, 2520));
            Assert.IsTrue(UiFontShaderLogic.IsScreenParamsStale(0f, 0f, 1080, 2520));
        }

        [Test]
        public void NextDebugShaderName_CyclesDeterministicallyFromCurrentShader()
        {
            string s1 = UiFontShaderLogic.NextDebugShaderName(UiFontShaderLogic.UiOverlaySdfShaderName);
            string s2 = UiFontShaderLogic.NextDebugShaderName(s1);
            string s3 = UiFontShaderLogic.NextDebugShaderName(s2);

            Assert.AreEqual(UiFontShaderLogic.StockFullSdfShaderName, s1);
            Assert.AreEqual(UiFontShaderLogic.StockMobileSdfShaderName, s2);
            Assert.AreEqual(UiFontShaderLogic.UiOverlaySdfShaderName, s3);
            Assert.AreEqual(UiFontShaderLogic.UiOverlaySdfShaderName, UiFontShaderLogic.NextDebugShaderName("Unknown/Shader"));
        }

        [Test]
        public void ComputeOverlaySdfScale_MatchesExactOverlayIdentityAndGuardsZero()
        {
            // For Overlay Canvas, abs(UNITY_MATRIX_P * _ScreenParams) == (2, 2), so pixelSize == (0.5, 0.5),
            // rsqrt(0.5^2 + 0.5^2) == sqrt(2).
            float scale = UiFontShaderLogic.ComputeOverlaySdfScale(1.0f, 7.0f, 0.0f, 1.0f, 1.0f);
            Assert.AreEqual(System.Math.Sqrt(2.0) * 7.0, scale, 1e-4);

            // Negative texcoord1.y encodes bold; magnitude must be used.
            float boldScale = UiFontShaderLogic.ComputeOverlaySdfScale(-1.0f, 7.0f, 0.0f, 1.0f, 1.0f);
            Assert.AreEqual(scale, boldScale, 1e-4);

            // Zero/degenerate inputs must stay finite and positive.
            float safe = UiFontShaderLogic.ComputeOverlaySdfScale(0.0f, 7.0f, 0.0f, 0.0f, 0.0f);
            Assert.Greater(safe, 0f);
            Assert.IsFalse(float.IsNaN(safe) || float.IsInfinity(safe));
        }

        [Test]
        public void FormatDiagnosticsOverlay_IncludesApiZTestScreenParamsAndFlags()
        {
            string line = UiFontShaderLogic.FormatDiagnosticsOverlay(
                graphicsApi: "OpenGLES3",
                uiShaderName: UiFontShaderLogic.UiOverlaySdfShaderName,
                usesDedicatedUiMaterial: true,
                fontAssetZTest: 4f,
                uiMaterialZTest: -1f,
                globalZTest: 8f,
                screenWidth: 1080,
                screenHeight: 2520,
                screenParamsX: 1080f,
                screenParamsY: 2520f,
                canvasScaleFactor: 1.0f);

            StringAssert.Contains("API=OpenGLES3", line);
            StringAssert.Contains("sh=UiSdf(inst)", line);
            StringAssert.Contains("matZ=4!", line);
            StringAssert.Contains("uiZ=none", line);
            StringAssert.Contains("gZ=8", line);
            StringAssert.Contains("scr=1080x2520", line);
            StringAssert.Contains("sp=1080x2520", line);
            StringAssert.Contains("cs=1.00", line);
        }

        [Test]
        public void FormatDiagnosticsOverlay_FlagsStaleScreenParams()
        {
            string line = UiFontShaderLogic.FormatDiagnosticsOverlay(
                graphicsApi: "Vulkan",
                uiShaderName: UiFontShaderLogic.StockFullSdfShaderName,
                usesDedicatedUiMaterial: false,
                fontAssetZTest: 4f,
                uiMaterialZTest: 4f,
                globalZTest: 8f,
                screenWidth: 1080,
                screenHeight: 2520,
                screenParamsX: 540f,
                screenParamsY: 1260f,
                canvasScaleFactor: 1.0f);

            StringAssert.Contains("sh=DF(shared)", line);
            StringAssert.Contains("uiZ=4!", line);
            StringAssert.Contains("sp=540x1260!", line);
        }
    }
}
