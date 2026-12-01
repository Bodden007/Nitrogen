using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using System;
using static Nitrogen.Controls.EngineTachometer.TachometerParameters;
using System.Globalization;

namespace Nitrogen.Controls.EngineTachometer
{
    /// <summary>Неподвижная шкала и кеш подписей.</summary>
    internal sealed class TachometerScale : Control
    {
        private readonly Pen _scalePen =
            new Pen(Brushes.White, 2);

        private readonly Pen _majorTickPen =
            new Pen(Brushes.White, 3);

        private readonly Pen _minorTickPen =
            new Pen(Brushes.White, 2);

        private readonly Brush _redZoneBrush =
            new SolidColorBrush(Colors.Red, 0.8);

        private readonly FormattedText[] _scaleLabels =
            new FormattedText[7];

        public TachometerScale()
        {
            IsHitTestVisible = false;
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
        }

        public override void Render(DrawingContext context)
        {
            base.Render(context);
            RenderScale(context, Bounds.Size);
        }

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
    }
}
