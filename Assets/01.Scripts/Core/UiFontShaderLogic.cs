using System;
using System.Globalization;

namespace BabinikuGPS.Core
{
    /// <summary>
    /// Pure C# rules for UGUI TMP shader isolation, overlay SDF antialiasing scale math, and dev-build diagnostics.
    /// Why: 3D TMPro.TextMeshPro.LoadFontAsset() (TMPro_Private.cs:502,521) stamps unity_GUIZTestMode = 4 (LEqual) onto
    /// the shared font asset material, overriding Unity's global Always (8) for Screen Space - Overlay canvases against
    /// URP 2D's uncleared backbuffer depth. UGUI text uses a dedicated UI material on a hardcoded ZTest Always shader.
    /// </summary>
    public static class UiFontShaderLogic
    {
        public const string UiOverlaySdfShaderName = "BabinikuGPS/UI/TMP Distance Field";
        public const string UiOverlayMaterialResourcePath = "UiTmpSdfOverlay";
        public const string StockFullSdfShaderName = "TextMeshPro/Distance Field";
        public const string StockMobileSdfShaderName = "TextMeshPro/Mobile/Distance Field";
        public const string StockOverlaySdfShaderName = "TextMeshPro/Distance Field Overlay";

        public const float ZTestUnset = -1f;
        public const float ZTestAlways = 8f;
        public const float ZTestLessEqual = 4f;

        /// <summary>
        /// Returns true if a TMP font material should be given a dedicated UGUI runtime instance on our overlay UI shader.
        /// Skips 3D world-space Overlay materials (e.g. MapLabelManager's "TextMeshPro/Distance Field Overlay").
        /// </summary>
        public static bool ShouldIsolateForOverlayUi(string shaderName)
        {
            if (string.IsNullOrEmpty(shaderName))
                return false;

            if (shaderName.IndexOf("TextMeshPro/", StringComparison.Ordinal) == 0 &&
                shaderName.IndexOf("Overlay", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return false;
            }

            return true;
        }

        /// <summary>
        /// Returns true if a per-material unity_GUIZTestMode value would force depth testing on an Overlay canvas.
        /// Unset (&lt;= 0, including Material.GetFloat default 0 / CompareFunction.Disabled) defers to Unity's global,
        /// and Always (8) disables depth rejection; any other positive CompareFunction (such as 4 = LEqual) is poisoned.
        /// </summary>
        public static bool IsZTestPoisoned(float materialZTest)
        {
            if (materialZTest <= 0f)
                return false;

            return Math.Abs(materialZTest - ZTestAlways) > 0.01f;
        }

        /// <summary>Returns true when _ScreenParams.xy sampled during canvas rendering disagrees with Screen.width/height.</summary>
        public static bool IsScreenParamsStale(float screenParamsX, float screenParamsY, int screenWidth, int screenHeight)
        {
            if (screenWidth <= 0 || screenHeight <= 0)
                return false;

            return Math.Abs(screenParamsX - screenWidth) > 1.5f ||
                   Math.Abs(screenParamsY - screenHeight) > 1.5f;
        }

        /// <summary>Cycles shaders for the 3-finger dev toggle based on the live shader instead of a static bool.</summary>
        public static string NextDebugShaderName(string currentShaderName)
        {
            if (string.Equals(currentShaderName, UiOverlaySdfShaderName, StringComparison.Ordinal))
                return StockFullSdfShaderName;

            if (string.Equals(currentShaderName, StockFullSdfShaderName, StringComparison.Ordinal))
                return StockMobileSdfShaderName;

            return UiOverlaySdfShaderName;
        }

        /// <summary>Compact shader label for the dev-build on-screen readout.</summary>
        public static string ShortShaderTag(string shaderName)
        {
            if (string.IsNullOrEmpty(shaderName))
                return "none";

            if (string.Equals(shaderName, UiOverlaySdfShaderName, StringComparison.Ordinal))
                return "UiSdf";

            if (string.Equals(shaderName, StockFullSdfShaderName, StringComparison.Ordinal))
                return "DF";

            if (string.Equals(shaderName, StockMobileSdfShaderName, StringComparison.Ordinal))
                return "Mob";

            if (string.Equals(shaderName, StockOverlaySdfShaderName, StringComparison.Ordinal))
                return "Ovl";

            int slash = shaderName.LastIndexOf('/');
            return slash >= 0 && slash + 1 < shaderName.Length ? shaderName.Substring(slash + 1) : shaderName;
        }

        /// <summary>
        /// Exact CPU counterpart of UiTmpSdfOverlay.shader's orthographic Overlay AA scale math.
        /// For a Screen Space - Overlay canvas, UNITY_MATRIX_P[0][0] * W == 2 and UNITY_MATRIX_P[1][1] * H == 2 identically,
        /// so replacing abs(mul((float2x2)UNITY_MATRIX_P, _ScreenParams.xy)) with (2, 2) removes per-camera global dependence.
        /// </summary>
        public static float ComputeOverlaySdfScale(
            float texcoord1Y,
            float gradientScale,
            float sharpness,
            float scaleX,
            float scaleY)
        {
            float denomX = Math.Max(Math.Abs(scaleX) * 2.0f, 1e-4f);
            float denomY = Math.Max(Math.Abs(scaleY) * 2.0f, 1e-4f);
            float px = 1.0f / denomX;
            float py = 1.0f / denomY;
            float dot = Math.Max(px * px + py * py, 1e-8f);
            float invLen = (float)(1.0 / Math.Sqrt(dot));
            float scale = invLen * Math.Abs(texcoord1Y) * gradientScale * (sharpness + 1.0f);
            return Math.Max(scale, 1e-4f);
        }

        public static string FormatDiagnosticsOverlay(
            string graphicsApi,
            string uiShaderName,
            bool usesDedicatedUiMaterial,
            float fontAssetZTest,
            float uiMaterialZTest,
            float globalZTest,
            int screenWidth,
            int screenHeight,
            float screenParamsX,
            float screenParamsY,
            float canvasScaleFactor)
        {
            string tag = ShortShaderTag(uiShaderName);
            string ownership = usesDedicatedUiMaterial ? "inst" : "shared";
            string matZ = FormatZTestValue(fontAssetZTest);
            string uiZ = FormatZTestValue(uiMaterialZTest);
            string gZ = FormatZTestValue(globalZTest);
            string spMark = IsScreenParamsStale(screenParamsX, screenParamsY, screenWidth, screenHeight) ? "!" : "";

            string line1 = string.Format(
                CultureInfo.InvariantCulture,
                "API={0}  sh={1}({2})  matZ={3}  uiZ={4}  gZ={5}",
                string.IsNullOrEmpty(graphicsApi) ? "?" : graphicsApi,
                tag,
                ownership,
                matZ,
                uiZ,
                gZ);

            string line2 = string.Format(
                CultureInfo.InvariantCulture,
                "scr={0}x{1}  sp={2:0}x{3:0}{4}  cs={5:0.00}",
                screenWidth,
                screenHeight,
                screenParamsX,
                screenParamsY,
                spMark,
                canvasScaleFactor);

            return line1 + "\n" + line2;
        }

        private static string FormatZTestValue(float value)
        {
            if (value <= 0f)
                return "none";

            string num = Math.Abs(value - Math.Round(value)) < 0.01f
                ? ((int)Math.Round(value)).ToString(CultureInfo.InvariantCulture)
                : value.ToString("0.0", CultureInfo.InvariantCulture);

            return IsZTestPoisoned(value) ? num + "!" : num;
        }
    }
}
