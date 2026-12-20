using System;
using System.Globalization;

namespace ZSE.Launcher.Core
{
    public readonly struct DownloadMetrics
    {
        public double BytesPerSecond { get; }
        public double? EstimatedSecondsRemaining { get; }
        public string FormattedSpeed { get; }
        public string FormattedEta { get; }

        public DownloadMetrics(double bytesPerSecond, double? estimatedSecondsRemaining, string formattedSpeed, string formattedEta)
        {
            BytesPerSecond = bytesPerSecond;
            EstimatedSecondsRemaining = estimatedSecondsRemaining;
            FormattedSpeed = formattedSpeed;
            FormattedEta = formattedEta;
        }
    }

    /// <summary>
    /// Exponential moving-average download speed &amp; ETA estimator.
    /// Completely safe against 0 bytes, 0 elapsed time, regressions, or NaN/Infinity.
    /// </summary>
    public sealed class DownloadSpeedEstimator
    {
        private static readonly CultureInfo GermanCulture = CultureInfo.GetCultureInfo("de-DE");

        private readonly double _smoothingFactor;
        private long _lastBytes;
        private double _lastElapsedSeconds;
        private double _smoothedBytesPerSecond;
        private bool _hasSample;

        public DownloadSpeedEstimator(double smoothingFactor = 0.35)
        {
            _smoothingFactor = Math.Clamp(smoothingFactor, 0.05, 1.0);
        }

        public void Reset()
        {
            _lastBytes = 0;
            _lastElapsedSeconds = 0;
            _smoothedBytesPerSecond = 0;
            _hasSample = false;
        }

        public DownloadMetrics Update(long bytesReceived, long totalBytes, double elapsedSeconds)
        {
            long safeBytes = Math.Max(0L, bytesReceived);
            double safeElapsed = double.IsNaN(elapsedSeconds) || double.IsInfinity(elapsedSeconds) || elapsedSeconds < 0
                ? 0
                : elapsedSeconds;

            if (!_hasSample)
            {
                _hasSample = true;
                _lastBytes = safeBytes;
                _lastElapsedSeconds = safeElapsed;
                if (safeBytes > 0 && safeElapsed > 0.001)
                {
                    _smoothedBytesPerSecond = safeBytes / safeElapsed;
                }
            }
            else if (safeBytes < _lastBytes)
            {
                // New download phase started
                _lastBytes = safeBytes;
                _lastElapsedSeconds = safeElapsed;
                _smoothedBytesPerSecond = 0;
            }
            else
            {
                double dt = safeElapsed - _lastElapsedSeconds;
                long dBytes = safeBytes - _lastBytes;
                if (dt >= 0.05 && dBytes >= 0)
                {
                    double instantRate = dBytes / dt;
                    if (!double.IsNaN(instantRate) && !double.IsInfinity(instantRate))
                    {
                        _smoothedBytesPerSecond = _smoothedBytesPerSecond <= 0
                            ? instantRate
                            : (_smoothingFactor * instantRate) + ((1.0 - _smoothingFactor) * _smoothedBytesPerSecond);
                    }

                    _lastBytes = safeBytes;
                    _lastElapsedSeconds = safeElapsed;
                }
            }

            double? etaSeconds = ComputeEtaSeconds(safeBytes, totalBytes, _smoothedBytesPerSecond);
            return new DownloadMetrics(
                _smoothedBytesPerSecond,
                etaSeconds,
                FormatSpeed(_smoothedBytesPerSecond),
                FormatEta(etaSeconds));
        }

        public static double? ComputeEtaSeconds(long bytesReceived, long totalBytes, double bytesPerSecond)
        {
            if (totalBytes <= 0 || bytesPerSecond <= 0 || double.IsNaN(bytesPerSecond) || double.IsInfinity(bytesPerSecond))
            {
                return null;
            }

            long remaining = totalBytes - Math.Max(0L, bytesReceived);
            if (remaining <= 0)
            {
                return 0;
            }

            double seconds = remaining / bytesPerSecond;
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds > TimeSpan.FromDays(7).TotalSeconds)
            {
                return null;
            }

            return seconds;
        }

        public static string FormatSpeed(double bytesPerSecond)
        {
            if (bytesPerSecond <= 0 || double.IsNaN(bytesPerSecond) || double.IsInfinity(bytesPerSecond))
            {
                return "—";
            }

            const double kb = 1024.0;
            const double mb = kb * 1024.0;

            if (bytesPerSecond >= mb)
            {
                return string.Format(GermanCulture, "{0:F1} MB/s", bytesPerSecond / mb);
            }

            if (bytesPerSecond >= kb)
            {
                return string.Format(GermanCulture, "{0:F0} KB/s", bytesPerSecond / kb);
            }

            return string.Format(GermanCulture, "{0:F0} B/s", bytesPerSecond);
        }

        public static string FormatEta(double? etaSeconds)
        {
            if (!etaSeconds.HasValue || double.IsNaN(etaSeconds.Value) || double.IsInfinity(etaSeconds.Value) || etaSeconds.Value < 0)
            {
                return "—";
            }

            if (etaSeconds.Value < 1.0)
            {
                return "gleich fertig";
            }

            long rounded = (long)Math.Ceiling(etaSeconds.Value);
            if (rounded < 60)
            {
                return $"~{rounded} s";
            }

            long minutes = rounded / 60;
            long seconds = rounded % 60;
            if (minutes < 60)
            {
                return seconds > 0 ? $"~{minutes} min {seconds:D2} s" : $"~{minutes} min";
            }

            long hours = minutes / 60;
            long remMinutes = minutes % 60;
            return $"~{hours} h {remMinutes:D2} min";
        }
    }
}
