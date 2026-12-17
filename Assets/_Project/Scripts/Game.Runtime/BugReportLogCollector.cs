using System;
using System.Collections.Generic;
using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Persistent thread-safe Unity console log collector attached to ZseGameApp / AlphaBugReportOverlay.
    /// Captures all logs, warnings, errors, and exceptions into a bounded ring buffer for bug snapshots.
    /// Zero static mutable state (Unity 6.7 LTS UAL0010/UAL0013 compliant).
    /// </summary>
    public sealed class BugReportLogCollector : MonoBehaviour
    {
        private readonly BugLogRingBuffer _ringBuffer = new BugLogRingBuffer(BugLogRingBuffer.DefaultCapacity);
        private bool _subscribed;

        public BugLogRingBuffer RingBuffer => _ringBuffer;

        private void OnEnable()
        {
            if (!_subscribed)
            {
                Application.logMessageReceivedThreaded += HandleLogMessageReceived;
                _subscribed = true;
            }
        }

        private void OnDisable()
        {
            if (_subscribed)
            {
                Application.logMessageReceivedThreaded -= HandleLogMessageReceived;
                _subscribed = false;
            }
        }

        public List<BugLogEntry> SnapshotEntries(int maxEntries = BugLogRingBuffer.DefaultCapacity)
        {
            return _ringBuffer.SnapshotEntries(maxEntries);
        }

        public void GetCounts(out int bufferedCount, out int totalLogs, out int totalWarnings, out int totalErrors)
        {
            _ringBuffer.GetCounts(out bufferedCount, out totalLogs, out totalWarnings, out totalErrors);
        }

        public void RecordSyntheticEntry(string level, string message, string stackTrace = "")
        {
            _ringBuffer.Add(DateTime.UtcNow, level, message, stackTrace);
        }

        private void HandleLogMessageReceived(string condition, string stackTrace, LogType type)
        {
            _ringBuffer.Add(DateTime.UtcNow, MapLogType(type), condition, stackTrace);
        }

        private static string MapLogType(LogType type)
        {
            switch (type)
            {
                case LogType.Error: return "Error";
                case LogType.Assert: return "Assert";
                case LogType.Warning: return "Warning";
                case LogType.Exception: return "Exception";
                default: return "Log";
            }
        }
    }
}
