using Avalonia;
using Avalonia.Controls;
using static Nitrogen.Controls.EngineTachometer.TachometerParameters;

namespace Nitrogen.Controls.EngineTachometer
{
    /// <summary>Публичный контракт и композиция тахометра.</summary>
    public class TachometerControl : Grid
    {
        private readonly TachometerNeedle _needle;
        private readonly TachometerAnimation _animation;

        // DEBUG BEGIN
#if DEBUG
        private readonly TachometerDiagnostics _diagnostics = new();
#endif
        // DEBUG END

        public static readonly StyledProperty<double> CurrentRPMProperty =
            AvaloniaProperty.Register<TachometerControl, double>(nameof(CurrentRPM), 0);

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
            // DEBUG BEGIN
#if DEBUG
            _needle = new TachometerNeedle(_diagnostics);
#else
            _needle = new TachometerNeedle();
#endif
            // DEBUG END

            Children.Add(new TachometerScale());
            Children.Add(_needle);
            Children.Add(new TachometerHub());

            _animation = new TachometerAnimation(UpdateNeedle);
            AttachedToVisualTree += (_, _) =>
                _animation.Synchronize(double.IsFinite(CurrentRPM) ? CurrentRPM : MinRPM);
            DetachedFromVisualTree += (_, _) => _animation.Stop();
        }

        private void StartAnimation()
        {
            if (VisualRoot != null)
                _animation.Start(CurrentRPM);
        }

        private void UpdateNeedle(double rpm)
        {
            // DEBUG BEGIN
#if DEBUG
            var sample = _diagnostics.BeginUpdate();
#endif
            // DEBUG END
            _needle.SetRPM(rpm);
            // DEBUG BEGIN
#if DEBUG
            _diagnostics.EndUpdate(sample, CurrentRPM);
#endif
            // DEBUG END
        }
    }
}
