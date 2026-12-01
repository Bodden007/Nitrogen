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
    /// Тахометр двигателя с независимыми визуальными слоями,
    /// кешированием геометрии и плавным вращением стрелки.
    /// </summary>
    public class TachometerControl : Grid
    {
        // DEBUG BEGIN
#if DEBUG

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

#endif
        // DEBUG END

        // Независимые визуальные слои.
        private readonly ScaleLayer _scaleLayer;
        private readonly NeedleLayer _needleLayer;
        private readonly HubLayer _hubLayer;

        // Трансформация поворота стрелки.
        private readonly RotateTransform _needleRotation = new();

        // Кеш геометрии стрелки.
        private StreamGeometry? _needleGeometry;

        // Размер контрола, для которого создана геометрия.
        private Size _needleGeometrySize;

        // Общие параметры шкалы.
        private const double MinRPM = 0;
        private const double MaxRPM = 6000;
        private const double StartAngle = -135.0;
        private const double EndAngle = 135.0;

        // Интервал обновления положения стрелки.
        private const int AnimationIntervalMs = 33;

        // Продолжительность перемещения стрелки.
        private const double AnimationDurationMs = 300;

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

        // Перо центральной заглушки.
        private readonly Pen _hubPen =
            new Pen(Brushes.Gray, 1);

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

            // Создаём неподвижную шкалу.
            _scaleLayer = new ScaleLayer(this);

            // Создаём вращающийся слой стрелки.
            _needleLayer = new NeedleLayer(this)
            {
                // Центр вращения совпадает с центром контрола.
                RenderTransformOrigin = new RelativePoint(
                    0.5,
                    0.5,
                    RelativeUnit.Relative),

                RenderTransform = _needleRotation
            };

            // Создаём неподвижную центральную заглушку.
            _hubLayer = new HubLayer(this);

            // Порядок добавления определяет порядок наложения.
            Children.Add(_scaleLayer);
            Children.Add(_needleLayer);
            Children.Add(_hubLayer);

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
                _displayedRPM = double.IsFinite(CurrentRPM)
                    ? CurrentRPM
                    : MinRPM;

                // Устанавливаем начальный угол стрелки.
                UpdateNeedleRotation();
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
            // Игнорируем некорректные входные значения.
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

            // Изменяем угол поворота стрелки.
            UpdateNeedleRotation();
        }

        /// <summary>
        /// Обновляет угол поворота кешированной геометрии.
        /// Не вызывает InvalidateVisual() напрямую.
        /// </summary>
        private void UpdateNeedleRotation()
        {
            // DEBUG BEGIN
#if DEBUG

            long updateStart = Stopwatch.GetTimestamp();

            long allocatedStart =
                GC.GetAllocatedBytesForCurrentThread();

            // Инициализация периода измерений.
            if (_debugPeriodStart == 0)
                _debugPeriodStart = updateStart;

            // Интервал между обновлениями трансформации.
            if (_debugLastUpdate != 0)
            {
                double intervalMs = Stopwatch
                    .GetElapsedTime(_debugLastUpdate, updateStart)
                    .TotalMilliseconds;

                _debugIntervalCount++;
                _debugIntervalTotalMs += intervalMs;

                _debugIntervalMaxMs = Math.Max(
                    _debugIntervalMaxMs,
                    intervalMs);
            }

            _debugLastUpdate = updateStart;

#endif
            // DEBUG END

            // Ограничиваем значение диапазоном шкалы.
            double clampedRPM = Math.Clamp(
                _displayedRPM,
                MinRPM,
                MaxRPM);

            // Нормализованное положение стрелки.
            double percent =
                (clampedRPM - MinRPM) / (MaxRPM - MinRPM);

            // Угол поворота относительно вертикали.
            double angle =
                StartAngle + percent * (EndAngle - StartAngle);

            // Обновляем визуальную трансформацию.
            _needleRotation.Angle = angle;

            // DEBUG BEGIN
#if DEBUG

            // Время обновления трансформации.
            double updateMs = Stopwatch
                .GetElapsedTime(updateStart)
                .TotalMilliseconds;

            // Объём выделенной памяти.
            long allocatedBytes =
                GC.GetAllocatedBytesForCurrentThread()
                - allocatedStart;

            // Накопление статистики трансформации.
            _debugUpdateCount++;
            _debugUpdateTotalMs += updateMs;

            _debugUpdateMaxMs = Math.Max(
                _debugUpdateMaxMs,
                updateMs);

            _debugAllocatedBytes += allocatedBytes;

            // Проверяем необходимость вывода статистики.
            PrintDebugStatistics();

#endif
            // DEBUG END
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

        /// <summary>
        /// Отрисовывает неподвижную центральную заглушку.
        /// Располагается поверх вращающейся стрелки.
        /// </summary>
        private void RenderHub(
            DrawingContext context,
            Size size)
        {
            if (size.Width <= 0 || size.Height <= 0)
                return;

            // DEBUG BEGIN
#if DEBUG

            Console.WriteLine("[Tachometer.Hub] Render");

#endif
            // DEBUG END

            // Центр тахометра.
            var center = new Point(
                size.Width / 2,
                size.Height / 2);

            // Заливка центральной заглушки.
            context.DrawEllipse(
                _hubBrush,
                null,
                center,
                15,
                15);

            // Контур центральной заглушки.
            context.DrawEllipse(
                null,
                _hubPen,
                center,
                15,
                15);
        }

        #endregion

        #region Needle rendering

        /// <summary>
        /// Возвращает кешированную геометрию стрелки.
        /// Пересоздаёт геометрию только при изменении размеров.
        /// </summary>
        private StreamGeometry GetNeedleGeometry(Size size)
        {
            // Возвращаем существующую геометрию,
            // если размеры контрола не изменились.
            if (_needleGeometry != null &&
                _needleGeometrySize == size)
            {
                return _needleGeometry;
            }

            // Центр тахометра.
            var center = new Point(
                size.Width / 2,
                size.Height / 2);

            // Радиус шкалы.
            double radius =
                Math.Min(size.Width, size.Height) / 2 * 0.9;

            // Размеры стрелки.
            const double needleWidth = 8.0;

            double needleLength = radius * 0.85;
            double halfWidth = needleWidth / 2;

            // Создаём исходную геометрию стрелки.
            var geometry = new StreamGeometry();

            using (var ctx = geometry.Open())
            {
                // Левая точка основания.
                ctx.BeginFigure(
                    new Point(
                        center.X - halfWidth,
                        center.Y),
                    true);

                // Правая точка основания.
                ctx.LineTo(
                    new Point(
                        center.X + halfWidth,
                        center.Y));

                // Острие стрелки направлено вверх.
                ctx.LineTo(
                    new Point(
                        center.X,
                        center.Y - needleLength));

                // Замыкаем треугольник.
                ctx.EndFigure(true);
            }

            // Сохраняем геометрию и соответствующие ей размеры.
            _needleGeometry = geometry;
            _needleGeometrySize = size;

            // DEBUG BEGIN
#if DEBUG

            _debugGeometryBuildCount++;

#endif
            // DEBUG END

            return geometry;
        }

        /// <summary>
        /// Отрисовывает кешированную геометрию стрелки.
        /// Фактический угол определяется RotateTransform.
        /// </summary>
        private void RenderNeedle(
            DrawingContext context,
            Size size)
        {
            if (size.Width <= 0 || size.Height <= 0)
                return;

            // DEBUG BEGIN
#if DEBUG

            // Начало измерения времени и аллокаций.
            long renderStart = Stopwatch.GetTimestamp();

            long allocatedStart =
                GC.GetAllocatedBytesForCurrentThread();

#endif
            // DEBUG END

            // Получаем готовую геометрию стрелки.
            var geometry = GetNeedleGeometry(size);

            // Формируем команду отрисовки.
            context.DrawGeometry(
                Brushes.Red,
                null,
                geometry);

            // DEBUG BEGIN
#if DEBUG

            // Время формирования команды отрисовки.
            double renderMs = Stopwatch
                .GetElapsedTime(renderStart)
                .TotalMilliseconds;

            // Объём выделенной памяти.
            long allocatedBytes =
                GC.GetAllocatedBytesForCurrentThread()
                - allocatedStart;

            // Накопление статистики отрисовки.
            _debugNeedleRenderCount++;
            _debugNeedleRenderTotalMs += renderMs;

            _debugNeedleRenderMaxMs = Math.Max(
                _debugNeedleRenderMaxMs,
                renderMs);

            _debugNeedleAllocatedBytes += allocatedBytes;

#endif
            // DEBUG END
        }

        #endregion

        // DEBUG BEGIN
#if DEBUG

        #region Debug statistics

        /// <summary>
        /// Выводит статистику трансформации, отрисовки
        /// и суммарных затрат обоих измеряемых участков.
        /// </summary>
        private void PrintDebugStatistics()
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
                $"RPM: {CurrentRPM:F0} | " +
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

        #endregion

#endif
        // DEBUG END

        #region Visual layers

        /// <summary>
        /// Независимый статический визуальный слой.
        /// Содержит окружность, красную зону,
        /// деления и текстовые подписи.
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
        /// Независимый вращающийся слой стрелки.
        /// Использует кешированную геометрию.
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

        /// <summary>
        /// Независимый неподвижный слой центральной заглушки.
        /// Располагается поверх вращающейся стрелки.
        /// </summary>
        private sealed class HubLayer : Control
        {
            private readonly TachometerControl _owner;

            public HubLayer(TachometerControl owner)
            {
                _owner = owner;

                // Слой не обрабатывает пользовательский ввод.
                IsHitTestVisible = false;
            }

            public override void Render(DrawingContext context)
            {
                base.Render(context);

                _owner.RenderHub(context, Bounds.Size);
            }
        }

        #endregion
    }
}