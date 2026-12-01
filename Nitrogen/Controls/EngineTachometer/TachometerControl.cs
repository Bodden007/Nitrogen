using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using System;
using System.Diagnostics;
using System.Globalization;

namespace Nitrogen.Controls.EngineTachometer
{
    /// <summary>
    /// Тахометр двигателя с независимыми визуальными слоями
    /// и плавной интерполяцией положения стрелки.
    /// </summary>
    public class TachometerControl : Grid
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

        // Независимые визуальные слои.
        private readonly ScaleLayer _scaleLayer;
        private readonly NeedleLayer _needleLayer;

        // Общие параметры шкалы.
        private const double MinRPM = 0;
        private const double MaxRPM = 6000;
        private const double StartAngle = -135.0;
        private const double EndAngle = 135.0;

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

        // Перо внешней окружности.
        private readonly Pen _scalePen =
            new Pen(Brushes.White, 2);

        // Кисть центральной заглушки.
        private readonly Brush _hubBrush =
            new SolidColorBrush(Colors.Silver);

        // Перо основных делений шкалы.
        private readonly Pen _majorTickPen =
            new Pen(Brushes.White, 3);

        // Перо промежуточных делений шкалы.
        private readonly Pen _minorTickPen =
            new Pen(Brushes.White, 2);

        // Кисть красной зоны.
        private readonly Brush _redZoneBrush =
            new SolidColorBrush(Colors.Red, 0.8);

        // Кеш текстовых подписей шкалы (0–6).
        private readonly FormattedText[] _scaleLabels =
            new FormattedText[7];

        // Входное свойство фактических оборотов двигателя.
        public static readonly StyledProperty<double>
            CurrentRPMProperty =
                AvaloniaProperty.Register<TachometerControl, double>(
                    nameof(CurrentRPM),
                    0);

        /// <summary>
        /// Фактические обороты двигателя.
        /// </summary>
        public double CurrentRPM
        {
            get => GetValue(CurrentRPMProperty);
            set => SetValue(CurrentRPMProperty, value);
        }

        static TachometerControl()
        {
            // Изменение входного значения запускает анимацию.
            CurrentRPMProperty.Changed
                .AddClassHandler<TachometerControl>(
                    (control, _) => control.StartAnimation());
        }

        public TachometerControl()
        {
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

            // Создаём независимые визуальные слои.
            _scaleLayer = new ScaleLayer(this);
            _needleLayer = new NeedleLayer(this);

            // Статическая шкала располагается снизу.
            Children.Add(_scaleLayer);

            // Динамическая стрелка располагается поверх шкалы.
            Children.Add(_needleLayer);

            // Инициализация таймера анимации.
            _animationTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(
                    AnimationIntervalMs)
            };

            _animationTimer.Tick += (_, _) => UpdateAnimation();

            // Синхронизация стрелки при открытии экрана.
            AttachedToVisualTree += (_, _) =>
            {
                _displayedRPM = CurrentRPM;

                // Инвалидируем только динамический слой.
                _needleLayer.InvalidateVisual();
            };

            // Остановка таймера при закрытии экрана.
            DetachedFromVisualTree += (_, _) =>
            {
                _animationTimer.Stop();
            };
        }

        #region Animation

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

            // Запоминаем время начала анимации.
            _animationStart = Stopwatch.GetTimestamp();

            // Запускаем таймер только при необходимости.
            if (!_animationTimer.IsEnabled)
                _animationTimer.Start();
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

            // Перерисовываем только динамический слой.
            // Статическая шкала не инвалидируется.
            _needleLayer.InvalidateVisual();
        }

        #endregion

        #region Static rendering

        /// <summary>
        /// Отрисовывает статические элементы тахометра:
        /// окружность, красную зону, деления и подписи.
        /// Не зависит от текущих оборотов двигателя.
        /// </summary>
        private void RenderScale(
            DrawingContext context,
            Size size)
        {
            if (size.Width <= 0 || size.Height <= 0)
                return;

            // DEBUG BEGIN
#if DEBUG

            Console.WriteLine("[Tachometer.Scale] Render");

#endif
            // DEBUG END

            // Центр тахометра.
            var center = new Point(
                size.Width / 2,
                size.Height / 2);

            // Полный угол шкалы.
            double totalAngle = EndAngle - StartAngle;

            // Радиус окружности.
            double radius =
                Math.Min(size.Width, size.Height) / 2 * 0.9;

            // 1. ВНЕШНЯЯ ОКРУЖНОСТЬ

            context.DrawEllipse(
                null,
                _scalePen,
                center,
                radius,
                radius);

            // 2. КРАСНАЯ ЗОНА (4000–6000 RPM)

            const double RedZoneStart = 4000;
            const double RedZoneEnd = 6000;

            double startDeg = StartAngle +
                totalAngle *
                ((RedZoneStart - MinRPM) / (MaxRPM - MinRPM));

            double endDeg = StartAngle +
                totalAngle *
                ((RedZoneEnd - MinRPM) / (MaxRPM - MinRPM));

            double startRad =
                (startDeg - 90.0) * (Math.PI / 180.0);

            // Аппроксимация дуги ломаной линией.
            var arcGeometry = new StreamGeometry();

            using (var ctx = arcGeometry.Open())
            {
                ctx.BeginFigure(
                    new Point(
                        center.X + radius * Math.Cos(startRad),
                        center.Y + radius * Math.Sin(startRad)),
                    false);

                const int segments = 20;

                for (int i = 1; i <= segments; i++)
                {
                    double t = (double)i / segments;

                    double currentDeg =
                        startDeg + (endDeg - startDeg) * t;

                    double currentRad =
                        (currentDeg - 90.0) * (Math.PI / 180.0);

                    ctx.LineTo(
                        new Point(
                            center.X +
                                radius * Math.Cos(currentRad),
                            center.Y +
                                radius * Math.Sin(currentRad)));
                }

                // Красная зона является незамкнутой линией.
                ctx.EndFigure(false);
            }

            // Толщина красной зоны зависит от радиуса.
            var thickPen = new Pen(
                _redZoneBrush,
                radius * 0.05);

            context.DrawGeometry(
                null,
                thickPen,
                arcGeometry);

            // 3. ДЕЛЕНИЯ И ТЕКСТОВЫЕ ПОДПИСИ

            const int totalTicks = 12;

            for (int i = 0; i <= totalTicks; i++)
            {
                bool isMajor = i % 2 == 0;

                double tickLength = isMajor ? 10 : 5;

                Pen tickPen = isMajor
                    ? _majorTickPen
                    : _minorTickPen;

                // Угол текущего деления.
                double currentAngleDeg = StartAngle +
                    totalAngle * (i / (double)totalTicks);

                double currentAngleRad =
                    (currentAngleDeg - 90.0) *
                    (Math.PI / 180.0);

                // Внешняя точка деления.
                double outerX =
                    center.X + radius * Math.Cos(currentAngleRad);

                double outerY =
                    center.Y + radius * Math.Sin(currentAngleRad);

                // Внутренняя точка деления.
                double innerRadius = radius - tickLength;

                double innerX =
                    center.X +
                    innerRadius * Math.Cos(currentAngleRad);

                double innerY =
                    center.Y +
                    innerRadius * Math.Sin(currentAngleRad);

                // Отрисовка деления.
                context.DrawLine(
                    tickPen,
                    new Point(outerX, outerY),
                    new Point(innerX, innerY));

                // Подписи только для основных делений.
                if (isMajor)
                {
                    double textRadius = radius - 35;

                    double textX =
                        center.X +
                        textRadius * Math.Cos(currentAngleRad);

                    double textY =
                        center.Y +
                        textRadius * Math.Sin(currentAngleRad);

                    // Используем кешированную подпись.
                    var formattedText = _scaleLabels[i / 2];

                    double offsetY = -formattedText.Height / 2;
                    double offsetX = -5;

                    using (context.PushTransform(
                        Matrix.CreateTranslation(
                            textX + offsetX,
                            textY + offsetY)))
                    {
                        context.DrawText(
                            formattedText,
                            new Point(0, 0));
                    }
                }
            }
        }

        #endregion

        #region Dynamic rendering

        /// <summary>
        /// Отрисовывает динамические элементы тахометра:
        /// стрелку и центральную заглушку.
        /// Вызывается при изменении отображаемых оборотов.
        /// </summary>
        private void RenderNeedle(
            DrawingContext context,
            Size size)
        {
            if (size.Width <= 0 || size.Height <= 0)
                return;

            // DEBUG BEGIN
#if DEBUG

            long renderStart = Stopwatch.GetTimestamp();

            long allocatedStart =
                GC.GetAllocatedBytesForCurrentThread();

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
                    _debugIntervalMaxMs,
                    intervalMs);
            }

            _debugLastRender = renderStart;

#endif
            // DEBUG END

            // Центр тахометра.
            var center = new Point(
                size.Width / 2,
                size.Height / 2);

            double totalAngle = EndAngle - StartAngle;

            double radius =
                Math.Min(size.Width, size.Height) / 2 * 0.9;

            // 4. СТРЕЛКА

            // Ограничиваем отображаемое значение диапазоном шкалы.
            double clampedRPM = Math.Clamp(
                _displayedRPM,
                MinRPM,
                MaxRPM);

            double percent =
                (clampedRPM - MinRPM) / (MaxRPM - MinRPM);

            // Угол поворота стрелки.
            double angleDeg =
                StartAngle + percent * totalAngle;

            double angleRad =
                (angleDeg - 90.0) * (Math.PI / 180.0);

            // Размеры стрелки.
            double needleWidth = 8.0;
            double needleLength = radius * 0.85;

            // Координаты острия стрелки.
            double tipX =
                center.X + needleLength * Math.Cos(angleRad);

            double tipY =
                center.Y + needleLength * Math.Sin(angleRad);

            // Перпендикуляр к направлению стрелки.
            double perpAngle = angleRad + Math.PI / 2;
            double halfWidth = needleWidth / 2;

            // Координаты основания стрелки.
            double baseX1 =
                center.X + halfWidth * Math.Cos(perpAngle);

            double baseY1 =
                center.Y + halfWidth * Math.Sin(perpAngle);

            double baseX2 =
                center.X - halfWidth * Math.Cos(perpAngle);

            double baseY2 =
                center.Y - halfWidth * Math.Sin(perpAngle);

            // Формируем треугольную геометрию стрелки.
            // Кеширование геометрии пока не реализуем.
            var arrowGeometry = new StreamGeometry();

            using (var ctx = arrowGeometry.Open())
            {
                ctx.BeginFigure(
                    new Point(baseX1, baseY1),
                    true);

                ctx.LineTo(new Point(baseX2, baseY2));
                ctx.LineTo(new Point(tipX, tipY));
                ctx.EndFigure(true);
            }

            context.DrawGeometry(
                Brushes.Red,
                null,
                arrowGeometry);

            // 5. ЦЕНТРАЛЬНАЯ ЗАГЛУШКА

            context.DrawEllipse(
                _hubBrush,
                null,
                center,
                15,
                15);

            context.DrawEllipse(
                null,
                new Pen(Brushes.Gray, 1),
                center,
                15,
                15);

            // DEBUG BEGIN
#if DEBUG

            // Время отрисовки и выделенная память.
            double renderMs = Stopwatch
                .GetElapsedTime(renderStart)
                .TotalMilliseconds;

            long allocatedBytes =
                GC.GetAllocatedBytesForCurrentThread()
                - allocatedStart;

            // Накопление статистики.
            _debugRenderCount++;
            _debugRenderTotalMs += renderMs;

            _debugRenderMaxMs = Math.Max(
                _debugRenderMaxMs,
                renderMs);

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
                    $"[Tachometer.Needle] " +
                    $"RPM: {CurrentRPM:F0} | " +
                    $"Render/s: {renderRate:F1} | " +
                    $"Render avg: " +
                    $"{_debugRenderTotalMs / _debugRenderCount:F3} ms | " +
                    $"Render max: {_debugRenderMaxMs:F3} ms | " +
                    $"Interval avg: {avgInterval:F2} ms | " +
                    $"Interval max: {_debugIntervalMaxMs:F2} ms | " +
                    $"Alloc avg: " +
                    $"{_debugAllocatedBytes / _debugRenderCount} B");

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

        #endregion

        #region Visual layers

        /// <summary>
        /// Независимый статический визуальный слой.
        /// Не инвалидируется при изменении RPM.
        /// </summary>
        private sealed class ScaleLayer : Control
        {
            private readonly TachometerControl _owner;

            public ScaleLayer(TachometerControl owner)
            {
                _owner = owner;

                // Слой не обрабатывает пользовательский ввод.
                IsHitTestVisible = false;
            }

            public override void Render(DrawingContext context)
            {
                base.Render(context);

                _owner.RenderScale(context, Bounds.Size);
            }
        }

        /// <summary>
        /// Независимый динамический визуальный слой.
        /// Инвалидируется таймером анимации.
        /// </summary>
        private sealed class NeedleLayer : Control
        {
            private readonly TachometerControl _owner;

            public NeedleLayer(TachometerControl owner)
            {
                _owner = owner;

                // Слой не обрабатывает пользовательский ввод.
                IsHitTestVisible = false;
            }

            public override void Render(DrawingContext context)
            {
                base.Render(context);

                _owner.RenderNeedle(context, Bounds.Size);
            }
        }

        #endregion
    }
}