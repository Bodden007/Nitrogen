using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using System;
using System.Globalization;
using System.Collections.Generic;
using System.Text;
using Avalonia.Threading;
using System.Diagnostics;


namespace Nitrogen.Controls.EngineTachometer
{
    public class TachometerControl : Control
    {

        // DEBUG BEGIN
#if DEBUG

        // Период вывода статистики, мс.
        private const double DebugIntervalMs = 5000;

        // Временные метки.
        private long _debugPeriodStart;
        private long _debugLastRender;

        // Количество вызовов Render.
        private int _debugRenderCount;

        // Время выполнения Render.
        private double _debugRenderTotalMs;
        private double _debugRenderMaxMs;

        // Интервалы между вызовами Render.
        private int _debugIntervalCount;
        private double _debugIntervalTotalMs;
        private double _debugIntervalMaxMs;

        // Объём выделенной памяти.
        private long _debugAllocatedBytes;

#endif
        // DEBUG END

        // DEBUG: Конец блока диагностики производительности.

        // Интервал обновления положения стрелки.
        private const int AnimationIntervalMs = 33;

        // Продолжительность перемещения стрелки.
        private const double AnimationDurationMs = 500;

        // Таймер анимации.
        private readonly DispatcherTimer _animationTimer;

        // Текущее отображаемое значение RPM.
        private double _displayedRPM;

        // Начальное и конечное значения анимации.
        private double _startRPM;
        private double _targetRPM;

        // Время начала анимации.
        private long _animationStart;

        // Перо для стрелки (создаем ОДИН раз)
        private readonly Pen _arrowPen;

        // Перо для шкалы (создаем ОДИН раз)
        private readonly Pen _scalePen;

        // Серебристая кисть для центральной заглушки
        private readonly Brush _hubBrush = new SolidColorBrush(Colors.Silver);

        // Жирная белая риска для основных делений
        private readonly Pen _majorTickPen = new Pen(Brushes.White, 3);

        // Тонкая серая риска для промежуточных (потом пригодится)
        private readonly Pen _minorTickPen = new Pen(Brushes.White, 2);

        private readonly Brush _redZoneBrush = new SolidColorBrush(Colors.Red, 0.8);

        // Кеш текстовых подписей шкалы (0–6).
        private readonly FormattedText[] _scaleLabels = new FormattedText[7];

        public static readonly StyledProperty<double> CurrentRPMProperty =
            AvaloniaProperty.Register<TachometerControl, double>(
                nameof(CurrentRPM),
                0);

        // Поле для хранения текущих оборотов
        //private double _currentRPM;

        // Свойство, которое мы будем менять извне
        public double CurrentRPM
        {
            get => GetValue(CurrentRPMProperty);
            set => SetValue(CurrentRPMProperty, value);
        }

        static TachometerControl()
        {
            CurrentRPMProperty.Changed.AddClassHandler<TachometerControl>(
                (control, _) => control.StartAnimation());
        }

        public TachometerControl()
        {
            // Красная стрелка, потолще, с круглым кончиком
            _arrowPen = new Pen(Brushes.Red, 4)
            {
                LineCap = PenLineCap.Round
            };

            // Белая обводка для круга
            _scalePen = new Pen(Brushes.White, 2);

            // Создаём текстовые подписи шкалы один раз.
            var typeface = new Typeface("Arial");

            for (int i = 0; i < _scaleLabels.Length; i++)
            {
                _scaleLabels[i] = new FormattedText(
                    i.ToString(),
                    CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight,
                    typeface,
                    16,
                    Brushes.White)
                {
                    TextAlignment = TextAlignment.Center
                };
            }

            // Инициализация таймера анимации стрелки.
            _animationTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(AnimationIntervalMs)
            };

            _animationTimer.Tick += (_, _) => UpdateAnimation();

            // Синхронизация стрелки при открытии экрана.
            AttachedToVisualTree += (_, _) =>
            {
                _displayedRPM = CurrentRPM;
                InvalidateVisual();
            };

            // Остановка анимации при закрытии экрана.
            DetachedFromVisualTree += (_, _) =>
            {
                _animationTimer.Stop();
            };
        }

        /// <summary>
        /// Запускает перемещение стрелки к новому значению RPM.
        /// </summary>
        private void StartAnimation()
        {
            if (!double.IsFinite(CurrentRPM))
                return;

            // Не запускаем анимацию вне визуального дерева.
            if (VisualRoot == null)
                return;

            // Начинаем движение из текущего положения стрелки.
            _startRPM = _displayedRPM;
            _targetRPM = CurrentRPM;

            _animationStart = Stopwatch.GetTimestamp();

            // Запускаем таймер только при необходимости.
            if (!_animationTimer.IsEnabled)
                _animationTimer.Start();
        }

        public override void Render(DrawingContext context)
        {
            base.Render(context);

            if (Bounds.Width <= 0 || Bounds.Height <= 0) return;

            // DEBUG BEGIN
#if DEBUG

            long renderStart = Stopwatch.GetTimestamp();
            long allocatedStart = GC.GetAllocatedBytesForCurrentThread();

            // Инициализация периода измерений.
            if (_debugPeriodStart == 0)
                _debugPeriodStart = renderStart;

            // Интервал между вызовами Render.
            if (_debugLastRender != 0)
            {
                double intervalMs = Stopwatch
                    .GetElapsedTime(_debugLastRender, renderStart)
                    .TotalMilliseconds;

                _debugIntervalCount++;
                _debugIntervalTotalMs += intervalMs;
                _debugIntervalMaxMs = Math.Max(
                    _debugIntervalMaxMs, intervalMs);
            }

            _debugLastRender = renderStart;

#endif
            // DEBUG END

            var center = new Point(Bounds.Width / 2, Bounds.Height / 2);

            const double MinRPM = 0;
            const double MaxRPM = 6000;
            const double StartAngle = -135.0;
            const double EndAngle = 135.0;

            double totalAngle = EndAngle - StartAngle;
            double radius = Math.Min(Bounds.Width, Bounds.Height) / 2 * 0.9;

            // 1. Внешний круг
            context.DrawEllipse(null, _scalePen, center, radius, radius);

            // 2. КРАСНАЯ ЗОНА (4000-6000 RPM) — через аппроксимацию дуги
            const double RedZoneStart = 4000;
            const double RedZoneEnd = 6000;

            double startDeg = StartAngle + (totalAngle * ((RedZoneStart - MinRPM) / (MaxRPM - MinRPM)));
            double endDeg = StartAngle + (totalAngle * ((RedZoneEnd - MinRPM) / (MaxRPM - MinRPM)));

            double startRad = (startDeg - 90.0) * (Math.PI / 180.0);
            double endRad = (endDeg - 90.0) * (Math.PI / 180.0);

            // Рисуем дугу через ломаную (надёжнее, чем ArcTo)
            var arcGeometry = new StreamGeometry();
            using (var ctx = arcGeometry.Open())
            {
                ctx.BeginFigure(new Point(center.X + radius * Math.Cos(startRad),
                                          center.Y + radius * Math.Sin(startRad)), false);

                int segments = 20;
                for (int i = 1; i <= segments; i++)
                {
                    double t = (double)i / segments;
                    double currentDeg = startDeg + (endDeg - startDeg) * t;
                    double currentRad = (currentDeg - 90.0) * (Math.PI / 180.0);

                    ctx.LineTo(new Point(center.X + radius * Math.Cos(currentRad),
                                         center.Y + radius * Math.Sin(currentRad)));
                }
            }

            // Рисуем толстой линией = имитация сектора
            var thickPen = new Pen(_redZoneBrush, radius * 0.05);
            context.DrawGeometry(null, thickPen, arcGeometry);

            // 3. РИСКИ И ТЕКСТ
            int totalTicks = 12;

            for (int i = 0; i <= totalTicks; i++)
            {
                bool isMajor = (i % 2 == 0);
                double tickLength = isMajor ? 10 : 5;
                Pen tickPen = isMajor ? _majorTickPen : _minorTickPen;

                double currentAngleDeg = StartAngle + (totalAngle * (i / (double)totalTicks));
                double currentAngleRad = (currentAngleDeg - 90.0) * (Math.PI / 180.0);

                double outerX = center.X + radius * Math.Cos(currentAngleRad);
                double outerY = center.Y + radius * Math.Sin(currentAngleRad);
                double innerRadius = radius - tickLength;
                double innerX = center.X + innerRadius * Math.Cos(currentAngleRad);
                double innerY = center.Y + innerRadius * Math.Sin(currentAngleRad);

                context.DrawLine(tickPen, new Point(outerX, outerY), new Point(innerX, innerY));

                if (isMajor)
                {
                    double textRadius = radius - 35;
                    double textX = center.X + textRadius * Math.Cos(currentAngleRad);
                    double textY = center.Y + textRadius * Math.Sin(currentAngleRad);

                    // Используем ранее созданную подпись шкалы.
                    var formattedText = _scaleLabels[i / 2];

                    formattedText.TextAlignment = TextAlignment.Center;
                    double offsetY = -formattedText.Height / 2;

                    double offsetX = -5;

                    using (context.PushTransform(Matrix.CreateTranslation(textX + offsetX, textY + offsetY)))
                    {
                        context.DrawText(formattedText, new Point(0, 0));
                    }
                }
            }

            // 4. СТРЕЛКА
            double clampedRPM = Math.Clamp(_displayedRPM, MinRPM, MaxRPM);
            double percent = (clampedRPM - MinRPM) / (MaxRPM - MinRPM);
            double angleDeg = StartAngle + percent * totalAngle;
            double angleRad = (angleDeg - 90.0) * (Math.PI / 180.0);

            double needleWidth = 8.0;
            double needleLength = radius * 0.85;

            double tipX = center.X + needleLength * Math.Cos(angleRad);
            double tipY = center.Y + needleLength * Math.Sin(angleRad);

            double perpAngle = angleRad + Math.PI / 2;
            double halfWidth = needleWidth / 2;

            double baseX1 = center.X + halfWidth * Math.Cos(perpAngle);
            double baseY1 = center.Y + halfWidth * Math.Sin(perpAngle);
            double baseX2 = center.X - halfWidth * Math.Cos(perpAngle);
            double baseY2 = center.Y - halfWidth * Math.Sin(perpAngle);

            var arrowGeometry = new StreamGeometry();
            using (var ctx = arrowGeometry.Open())
            {
                ctx.BeginFigure(new Point(baseX1, baseY1), true);
                ctx.LineTo(new Point(baseX2, baseY2));
                ctx.LineTo(new Point(tipX, tipY));
                ctx.EndFigure(true);
            }

            context.DrawGeometry(Brushes.Red, null, arrowGeometry);

            // 5. СТУПИЦА
            context.DrawEllipse(_hubBrush, null, center, 15, 15);
            context.DrawEllipse(null, new Pen(Brushes.Gray, 1), center, 15, 15);


            // DEBUG BEGIN
#if DEBUG

            // Время отрисовки и выделенная память.
            double renderMs = Stopwatch
                .GetElapsedTime(renderStart)
                .TotalMilliseconds;

            long allocatedBytes =
                GC.GetAllocatedBytesForCurrentThread() - allocatedStart;

            // Накопление статистики.
            _debugRenderCount++;
            _debugRenderTotalMs += renderMs;
            _debugRenderMaxMs = Math.Max(_debugRenderMaxMs, renderMs);
            _debugAllocatedBytes += allocatedBytes;

            // Проверка периода вывода.
            double elapsedMs = Stopwatch
                .GetElapsedTime(_debugPeriodStart)
                .TotalMilliseconds;

            if (elapsedMs >= DebugIntervalMs)
            {
                double renderRate =
                    _debugRenderCount * 1000.0 / elapsedMs;

                double avgInterval = _debugIntervalCount > 0
                    ? _debugIntervalTotalMs / _debugIntervalCount
                    : 0;

                Console.WriteLine(
                    $"[Tachometer] " +
                    $"RPM: {CurrentRPM:F0} | " +
                    $"Render/s: {renderRate:F1} | " +
                    $"Render avg: {_debugRenderTotalMs / _debugRenderCount:F3} ms | " +
                    $"Render max: {_debugRenderMaxMs:F3} ms | " +
                    $"Interval avg: {avgInterval:F2} ms | " +
                    $"Interval max: {_debugIntervalMaxMs:F2} ms | " +
                    $"Alloc avg: {_debugAllocatedBytes / _debugRenderCount} B");

                // Сброс статистики.
                _debugPeriodStart = Stopwatch.GetTimestamp();
                _debugRenderCount = 0;
                _debugRenderTotalMs = 0;
                _debugRenderMaxMs = 0;
                _debugIntervalCount = 0;
                _debugIntervalTotalMs = 0;
                _debugIntervalMaxMs = 0;
                _debugAllocatedBytes = 0;
            }

#endif
            // DEBUG END
        }

        /// <summary>
        /// Вычисляет положение стрелки по прошедшему времени.
        /// </summary>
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

            InvalidateVisual();
        }
    }
}

