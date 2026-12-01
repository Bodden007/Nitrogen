using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using System;
using static Nitrogen.Controls.EngineTachometer.TachometerParameters;

namespace Nitrogen.Controls.EngineTachometer
{
    /// <summary>Вращение и кеш геометрии стрелки.</summary>
    internal sealed class TachometerNeedle : Control
    {
        private readonly RotateTransform _needleRotation = new();
        private StreamGeometry? _needleGeometry;
        private Size _needleGeometrySize;

        // DEBUG BEGIN
#if DEBUG
        private readonly TachometerDiagnostics _diagnostics;
        public TachometerNeedle(TachometerDiagnostics diagnostics)
#else
        public TachometerNeedle()
#endif
        // DEBUG END
        {
            // DEBUG BEGIN
#if DEBUG
            _diagnostics = diagnostics;
#endif
            // DEBUG END
            IsHitTestVisible = false;
            RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);
            RenderTransform = _needleRotation;
        }

        /// <summary>Устанавливает угол по отображаемому RPM.</summary>
        public void SetRPM(double rpm)
        {
            double clampedRPM = Math.Clamp(rpm, MinRPM, MaxRPM);
            double percent = (clampedRPM - MinRPM) / (MaxRPM - MinRPM);
            _needleRotation.Angle = StartAngle + percent * (EndAngle - StartAngle);
        }

        public override void Render(DrawingContext context)
        {
            base.Render(context);
            RenderNeedle(context, Bounds.Size);
        }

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

            _diagnostics.GeometryBuilt();

#endif
            // DEBUG END

            return geometry;
        }

        private void RenderNeedle(
            DrawingContext context,
            Size size)
        {
            if (size.Width <= 0 || size.Height <= 0)
                return;

            // DEBUG BEGIN
#if DEBUG
            var sample = TachometerDiagnostics.BeginRender();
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
            _diagnostics.EndRender(sample);
#endif
            // DEBUG END
        }
    }
}
