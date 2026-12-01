using Avalonia.Threading;
using System;
using System.Diagnostics;

namespace Nitrogen.Controls.EngineTachometer
{
    /// <summary>Линейная интерполяция без зависимости от визуальных слоёв.</summary>
    internal sealed class TachometerAnimation
    {
        private const int AnimationIntervalMs = 33;
        private const double AnimationDurationMs = 100;
        private readonly DispatcherTimer _animationTimer;
        private readonly Action<double> _onUpdate;
        private double _displayedRPM;
        private double _startRPM;
        private double _targetRPM;
        private long _animationStart;

        public TachometerAnimation(Action<double> onUpdate)
        {
            _onUpdate = onUpdate;
            _animationTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(AnimationIntervalMs)
            };
            _animationTimer.Tick += (_, _) => UpdateAnimation();
        }

        public void Synchronize(double rpm)
        {
            _displayedRPM = rpm;
            _onUpdate(rpm);
        }

        public void Stop() => _animationTimer.Stop();

        public void Start(double rpm)
        {
            if (!double.IsFinite(rpm))
                return;
            _startRPM = _displayedRPM;
            _targetRPM = rpm;
            _animationStart = Stopwatch.GetTimestamp();
            if (!_animationTimer.IsEnabled)
                _animationTimer.Start();
        }

        private void UpdateAnimation()
        {
            double elapsedMs = Stopwatch
                .GetElapsedTime(_animationStart)
                .TotalMilliseconds;

            // Нормализованный прогресс анимации: 0..1.
            double progress = Math.Clamp(
                elapsedMs / AnimationDurationMs,
                0.0,
                1.0);

            // Линейная интерполяция.
            _displayedRPM = _startRPM +
                (_targetRPM - _startRPM) * progress;

            // Завершение анимации.
            if (progress >= 1.0)
            {
                _displayedRPM = _targetRPM;
                _animationTimer.Stop();
            }

            // Изменяем угол поворота стрелки.
            _onUpdate(_displayedRPM);
        }
    }
}
