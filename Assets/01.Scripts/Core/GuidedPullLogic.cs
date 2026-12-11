namespace BabinikuGPS.Core
{
    public static class GuidedPullLogic
    {
        public static bool[] EnsurePAndX(bool[] isP)
        {
            if (isP == null || isP.Length < 2)
                return isP == null ? new bool[0] : (bool[])isP.Clone();

            bool[] result = (bool[])isP.Clone();
            bool hasP = false;
            bool hasX = false;
            for (int i = 0; i < result.Length; i++)
            {
                hasP |= result[i];
                hasX |= !result[i];
            }
            if (!hasP) result[result.Length - 1] = true;
            else if (!hasX) result[result.Length - 1] = false;
            return result;
        }
    }
}
