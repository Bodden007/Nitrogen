using System;
using Nitrogen.Views.MainView;
using ReactiveUI;
using System.ComponentModel;
using System.Threading.Tasks;
using CoreLink.Client;
using CoreLink.Contracts.Core;
using CoreLink.Contracts.Registers;
using Nitrogen.CoreLink;
using System.Globalization;

namespace Nitrogen.Views.Settings.PressureSet;

public sealed class PressureSetControlViewModel : ReactiveObject, IDisposable
{
    private readonly MainViewModel _mainVm;
    private readonly CoreLinkClient _client;

    public PressureSetControlViewModel(MainViewModel mainVm)
    {
        _mainVm = mainVm;
        _client = mainVm.Client;

        _mainVm.PropertyChanged += MainVmOnPropertyChanged;
    }

    private readonly RegisterDefinition[] _readMap =
    [
        new(CoreLinkInputMap.Pressure_1SrcMin, RegisterType.Float),
        new(CoreLinkInputMap.Pressure_1SrcMax, RegisterType.Float),
        new(CoreLinkInputMap.Pressure_1TargMin, RegisterType.Float),
        new(CoreLinkInputMap.Pressure_1TargMax, RegisterType.Float)
    ];

    private readonly RegisterDefinition[] _writeMap =
    [
        new(CoreLinkHoldingMap.Pressure_1SrcMin, RegisterType.Float),
        new(CoreLinkHoldingMap.Pressure_1SrcMax, RegisterType.Float),
        new(CoreLinkHoldingMap.Pressure_1TargMin, RegisterType.Float),
        new(CoreLinkHoldingMap.Pressure_1TargMax, RegisterType.Float)
    ];

    private readonly float[] _buffer = new float[4];
    public string Pressure_1 => _mainVm.Pressure_1;

    private string _pressure_1SrcMinEdit = "";

    public string Pressure_1SrcMinEdit
    {
        get => _pressure_1SrcMinEdit;
        set => this.RaiseAndSetIfChanged(ref _pressure_1SrcMinEdit, value);
    }

    private string _pressure_1SrcMaxEdit = "";

    public string Pressure_1SrcMaxEdit
    {
        get => _pressure_1SrcMaxEdit;
        set => this.RaiseAndSetIfChanged(ref _pressure_1SrcMaxEdit, value);
    }

    private string _pressure_1TargMinEdit = "";

    public string Pressure_1TargMinEdit
    {
        get => _pressure_1TargMinEdit;
        set => this.RaiseAndSetIfChanged(ref _pressure_1TargMinEdit, value);
    }

    private string _pressure_1TargMaxEdit = "";

    public string Pressure_1TargMaxEdit
    {
        get => _pressure_1TargMaxEdit;
        set => this.RaiseAndSetIfChanged(ref _pressure_1TargMaxEdit, value);
    }
    public async Task LoadAsync()
    {
        Console.WriteLine("[DEBUG][PressureSet] Load started"); //DEBUG

        await _client.ReadBatchAsync(
            _readMap,
            _buffer,
            ModbusReadFunction.InputRegisters);

        Console.WriteLine($"[DEBUG][PressureSet] Read status: {_client.LastBatchReadStatus}"); //DEBUG

        if (_client.LastBatchReadStatus != CoreReadStatus.Ok)
            return;

        Console.WriteLine($"[DEBUG][PressureSet] Read values: {string.Join(", ", _buffer)}"); //DEBUG

        Pressure_1SrcMinEdit =
            _buffer[0].ToString("0.###", CultureInfo.InvariantCulture);

        Pressure_1SrcMaxEdit =
            _buffer[1].ToString("0.###", CultureInfo.InvariantCulture);

        Pressure_1TargMinEdit =
            _buffer[2].ToString("0.###", CultureInfo.InvariantCulture);

        Pressure_1TargMaxEdit =
            _buffer[3].ToString("0.###", CultureInfo.InvariantCulture);
    }

    public async Task SaveAsync()
    {
        Console.WriteLine("[DEBUG][PressureSet] Save started"); //DEBUG

        if (!TryParse(Pressure_1SrcMinEdit, out float srcMin) ||
            !TryParse(Pressure_1SrcMaxEdit, out float srcMax) ||
            !TryParse(Pressure_1TargMinEdit, out float targMin) ||
            !TryParse(Pressure_1TargMaxEdit, out float targMax))
        {
            Console.WriteLine("[DEBUG][PressureSet] Parse error"); //DEBUG
            return;
        }

        _buffer[0] = srcMin;
        _buffer[1] = srcMax;
        _buffer[2] = targMin;
        _buffer[3] = targMax;

        Console.WriteLine($"[DEBUG][PressureSet] Write values: {string.Join(", ", _buffer)}"); //DEBUG

        await _client.WriteBatchAsync(_writeMap, _buffer);

        Console.WriteLine($"[DEBUG][PressureSet] Batch write status: {_client.LastWriteStatus}"); //DEBUG

        if (_client.LastWriteStatus != CoreWriteStatus.Ok)
            return;

        Console.WriteLine($"[DEBUG][PressureSet] Apply command: Address={CoreLinkHoldingMap.Pressure_1SetPrm}, Value=1"); //DEBUG

        await _client.WriteAsync<ushort>(
            CoreLinkHoldingMap.Pressure_1SetPrm,
            1);

        Console.WriteLine($"[DEBUG][PressureSet] Command status: {_client.LastWriteStatus}"); //DEBUG
    }

    private void MainVmOnPropertyChanged(
        object? sender,
        PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.Pressure_1))
        {
            this.RaisePropertyChanged(nameof(Pressure_1));
        }
    }

    private static bool TryParse(string input, out float value)
    {
        return float.TryParse(
                   input.Replace(',', '.'),
                   NumberStyles.Float,
                   CultureInfo.InvariantCulture,
                   out value)
               && float.IsFinite(value);
    }

    public void Dispose()
    {
        _mainVm.PropertyChanged -= MainVmOnPropertyChanged;
    }
}
