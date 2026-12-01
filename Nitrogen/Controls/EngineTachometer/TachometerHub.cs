using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using System;
using static Nitrogen.Controls.EngineTachometer.TachometerParameters;

namespace Nitrogen.Controls.EngineTachometer
{
    /// <summary>Неподвижная центральная заглушка.</summary>
    internal sealed class TachometerHub : Control
    {
        private readonly Brush _hubBrush =
            new SolidColorBrush(Colors.Silver);

        private readonly Pen _hubPen =
            new Pen(Brushes.Gray, 1);

        public TachometerHub() => IsHitTestVisible = false;

        public override void Render(DrawingContext context)
        {
            base.Render(context);
            RenderHub(context, Bounds.Size);
        }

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
    }
}
