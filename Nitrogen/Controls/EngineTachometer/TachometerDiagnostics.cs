// DEBUG BEGIN
#if DEBUG
using System;
using System.Diagnostics;

namespace Nitrogen.Controls.EngineTachometer
{
    /// <summary>Статистика управляемого кода, не растеризации.</summary>
    internal sealed class TachometerDiagnostics
    {
        // Период вывода статистики, мс.
        private const double DebugIntervalMs = 5000;

        // Временные метки.
        private long _debugPeriodStart;
        private long _debugLastUpdate;

        // Статистика обновления трансформации.
        private int _debugUpdateCount;
        private double _debugUpdateTotalMs;
        private double _debugUpdateMaxMs;
        private long _debugAllocatedBytes;

        // Интервалы между обновлениями трансформации.
        private int _debugIntervalCount;
        private double _debugIntervalTotalMs;
        private double _debugIntervalMaxMs;

        // Статистика отрисовки стрелки.
        private int _debugNeedleRenderCount;
        private double _debugNeedleRenderTotalMs;
        private double _debugNeedleRenderMaxMs;
        private long _debugNeedleAllocatedBytes;

        // Количество пересозданий геометрии.
        private int _debugGeometryBuildCount;

        public (long Time, long Bytes) BeginUpdate()
        {
            long updateStart = Stopwatch.GetTimestamp();
            long allocatedStart = GC.GetAllocatedBytesForCurrentThread();
            if (_debugPeriodStart == 0)
                _debugPeriodStart = updateStart;
            if (_debugLastUpdate != 0)
            {
                double intervalMs = Stopwatch.GetElapsedTime(_debugLastUpdate, updateStart).TotalMilliseconds;
                _debugIntervalCount++;
                _debugIntervalTotalMs += intervalMs;
                _debugIntervalMaxMs = Math.Max(_debugIntervalMaxMs, intervalMs);
            }
            _debugLastUpdate = updateStart;
            return (updateStart, allocatedStart);
        }

        public void EndUpdate((long Time, long Bytes) sample, double rpm)
        {
            double ms = Stopwatch.GetElapsedTime(sample.Time).TotalMilliseconds;
            long bytes = GC.GetAllocatedBytesForCurrentThread() - sample.Bytes;
            _debugUpdateCount++;
            _debugUpdateTotalMs += ms;
            _debugUpdateMaxMs = Math.Max(_debugUpdateMaxMs, ms);
            _debugAllocatedBytes += bytes;
            PrintDebugStatistics(rpm);
        }

        public static (long Time, long Bytes) BeginRender() =>
            (Stopwatch.GetTimestamp(), GC.GetAllocatedBytesForCurrentThread());

        public void EndRender((long Time, long Bytes) sample)
        {
            double ms = Stopwatch.GetElapsedTime(sample.Time).TotalMilliseconds;
            long bytes = GC.GetAllocatedBytesForCurrentThread() - sample.Bytes;
            _debugNeedleRenderCount++;
            _debugNeedleRenderTotalMs += ms;
            _debugNeedleRenderMaxMs = Math.Max(_debugNeedleRenderMaxMs, ms);
            _debugNeedleAllocatedBytes += bytes;
        }

        public void GeometryBuilt() => _debugGeometryBuildCount++;

        private void PrintDebugStatistics(double rpm)
        {
            // Продолжительность текущего периода измерений.
            double elapsedMs = Stopwatch
                .GetElapsedTime(_debugPeriodStart)
                .TotalMilliseconds;

            // Выводим статистику не чаще одного раза в пять секунд.
            if (elapsedMs < DebugIntervalMs)
                return;

            // Частота обновления трансформации.
            double updateRate =
                _debugUpdateCount * 1000.0 / elapsedMs;

            // Частота вызовов RenderNeedle().
            double renderRate =
                _debugNeedleRenderCount * 1000.0 / elapsedMs;

            // Средний интервал между обновлениями.
            double avgInterval = _debugIntervalCount > 0
                ? _debugIntervalTotalMs / _debugIntervalCount
                : 0;

            // Среднее время обновления трансформации.
            double updateAvgMs = _debugUpdateCount > 0
                ? _debugUpdateTotalMs / _debugUpdateCount
                : 0;

            // Среднее время формирования команд отрисовки.
            double renderAvgMs = _debugNeedleRenderCount > 0
                ? _debugNeedleRenderTotalMs / _debugNeedleRenderCount
                : 0;

            // Средние аллокации трансформации.
            long updateAllocAvg = _debugUpdateCount > 0
                ? _debugAllocatedBytes / _debugUpdateCount
                : 0;

            // Средние аллокации отрисовки.
            long renderAllocAvg = _debugNeedleRenderCount > 0
                ? _debugNeedleAllocatedBytes / _debugNeedleRenderCount
                : 0;

            // Суммарные аллокации обоих участков.
            long totalAllocatedBytes =
                _debugAllocatedBytes +
                _debugNeedleAllocatedBytes;

            // Суммарное время обоих участков.
            double totalTimeMs =
                _debugUpdateTotalMs +
                _debugNeedleRenderTotalMs;

            // Суммарные аллокации в секунду.
            double allocatedPerSecond =
                totalAllocatedBytes * 1000.0 / elapsedMs;

            // Суммарное время выполнения в секунду.
            double totalTimePerSecond =
                totalTimeMs * 1000.0 / elapsedMs;

            // Суммарные аллокации на одно обновление.
            long totalAllocPerUpdate = _debugUpdateCount > 0
                ? totalAllocatedBytes / _debugUpdateCount
                : 0;

            // Суммарное время на одно обновление.
            double totalTimePerUpdate = _debugUpdateCount > 0
                ? totalTimeMs / _debugUpdateCount
                : 0;

            // Статистика трансформации.
            Console.WriteLine(
                $"[Tachometer.Transform] " +
                $"RPM: {rpm:F0} | " +
                $"Update/s: {updateRate:F1} | " +
                $"Update avg: {updateAvgMs:F3} ms | " +
                $"Update max: {_debugUpdateMaxMs:F3} ms | " +
                $"Interval avg: {avgInterval:F2} ms | " +
                $"Interval max: {_debugIntervalMaxMs:F2} ms | " +
                $"Alloc avg: {updateAllocAvg} B");

            // Статистика отрисовки стрелки.
            Console.WriteLine(
                $"[Tachometer.Needle] " +
                $"Render/s: {renderRate:F1} | " +
                $"Render avg: {renderAvgMs:F3} ms | " +
                $"Render max: {_debugNeedleRenderMaxMs:F3} ms | " +
                $"Alloc avg: {renderAllocAvg} B | " +
                $"Geometry builds: {_debugGeometryBuildCount}");

            // Суммарная статистика обоих участков.
            Console.WriteLine(
                $"[Tachometer.Total] " +
                $"Time/update: {totalTimePerUpdate:F3} ms | " +
                $"Alloc/update: {totalAllocPerUpdate} B | " +
                $"Time/s: {totalTimePerSecond:F3} ms | " +
                $"Alloc/s: {allocatedPerSecond:F0} B");

            // Сброс статистики трансформации.
            _debugUpdateCount = 0;
            _debugUpdateTotalMs = 0;
            _debugUpdateMaxMs = 0;
            _debugAllocatedBytes = 0;

            // Сброс статистики интервалов.
            _debugIntervalCount = 0;
            _debugIntervalTotalMs = 0;
            _debugIntervalMaxMs = 0;

            // Сброс статистики отрисовки.
            _debugNeedleRenderCount = 0;
            _debugNeedleRenderTotalMs = 0;
            _debugNeedleRenderMaxMs = 0;
            _debugNeedleAllocatedBytes = 0;

            // Сброс счётчика создания геометрии.
            _debugGeometryBuildCount = 0;

            // Начало нового периода измерений.
            _debugPeriodStart = Stopwatch.GetTimestamp();
        }
    }
}
#endif
// DEBUG END
