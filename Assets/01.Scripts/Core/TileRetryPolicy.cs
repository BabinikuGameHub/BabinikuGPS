namespace BabinikuGPS.Core
{
    /// <summary>
    /// Decides when failed map tiles are requested again: exponential backoff capped at 60 s, at once when the
    /// connection comes back, and never while offline.
    /// </summary>
    public sealed class TileRetryPolicy
    {
        private const double FirstDelaySeconds = 2.0;
        private const double MaxDelaySeconds = 60.0;
        // A retried tile is not in the error state while it downloads, so reset only after a longer quiet spell.
        private const double QuietResetSeconds = 30.0;

        private double _delay = FirstDelaySeconds;
        private double? _nextAt;
        private double? _cleanSince;
        private bool _wasOnline = true;

        public bool ShouldRetry(double now, bool hasErroredTiles, bool online)
        {
            if (!online)
            {
                _wasOnline = false;
                return false;
            }

            bool reconnected = !_wasOnline;
            _wasOnline = true;

            if (!hasErroredTiles)
            {
                _cleanSince ??= now;
                if (now - _cleanSince.Value >= QuietResetSeconds)
                {
                    _delay = FirstDelaySeconds;
                    _nextAt = null;
                }
                return false;
            }
            _cleanSince = null;

            if (reconnected)
            {
                _delay = FirstDelaySeconds;
                _nextAt = now + _delay;
                return true;
            }

            if (_nextAt == null)
            {
                _nextAt = now + _delay;
                return false;
            }

            if (now < _nextAt.Value)
                return false;

            _delay = System.Math.Min(_delay * 2.0, MaxDelaySeconds);
            _nextAt = now + _delay;
            return true;
        }
    }
}
