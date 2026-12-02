using System.Runtime.InteropServices;
using CSCore;
using CSCore.DMO;
using CSCore.Win32;

namespace VoiceRecorder.Services;

/// <summary>
/// Windows "Voice Capture DSP" (CLSID_CWMAudioAEC) in filter mode with SINGLE_CHANNEL_NSAGC:
/// noise suppression and/or automatic gain control over the microphone signal, without echo cancellation.
/// </summary>
/// <remarks>
/// Documented at learn.microsoft.com/windows/win32/medfound/voicecapturedmo. The DSP outputs only
/// 16-bit mono at 8 / 11.025 / 16 / 22.05 kHz, so this is voice quality: 22.05 kHz mono is used.
/// Property keys and the CLSID are taken from wmcodecdsp.h (Windows SDK 10.0.26100).
/// </remarks>
internal sealed class VoiceCaptureDsp : DmoStream
{
    public const int OutputSampleRate = 22050;

    private static readonly Guid ClsidVoiceCaptureDsp = new("745057c7-f353-4f2d-a7ee-58434477730e");
    private static readonly Guid IidMediaObject = new("d8ad0f58-5494-4102-97c5-ec798e59bcf4");
    private static readonly Guid IidPropertyStore = new("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99");

    // MFPKEY_WMAAECMA_* share one format id; property ids are PID_FIRST_USABLE (2) + n.
    private static readonly Guid AecPropertySet = new("6f52c567-0360-4bd2-9617-ccbf1421c939");
    private static readonly PropertyKey SystemModeKey = new(AecPropertySet, 2);   // VT_I4
    private static readonly PropertyKey DmoSourceModeKey = new(AecPropertySet, 3); // VT_BOOL
    private static readonly PropertyKey FeatureModeKey = new(AecPropertySet, 5);   // VT_BOOL
    private static readonly PropertyKey NoiseSuppressionKey = new(AecPropertySet, 8); // VT_I4
    private static readonly PropertyKey AutomaticGainControlKey = new(AecPropertySet, 9); // VT_BOOL

    /// <summary>AEC_SYSTEM_MODE.SINGLE_CHANNEL_NSAGC: no echo cancellation, no microphone array, one input stream.</summary>
    private const int SingleChannelNsAgc = 5;

    private readonly PlainPcmWaveSource _source;
    private readonly WaveFormat _outputFormat = new(OutputSampleRate, 16, 1);
    private readonly bool _noiseSuppression;
    private readonly bool _automaticGainControl;

    /// <param name="source">Microphone audio; converted here to 16-bit mono PCM, which the DSP accepts.</param>
    public VoiceCaptureDsp(IWaveSource source, bool noiseSuppression, bool automaticGainControl)
    {
        ArgumentNullException.ThrowIfNull(source);

        _source = new PlainPcmWaveSource(source.ToSampleSource().ToMono().ToWaveSource(16));
        _noiseSuppression = noiseSuppression;
        _automaticGainControl = automaticGainControl;

        Initialize();
    }

    public override bool CanSeek => false;

    public override long Position
    {
        get => 0;
        set => throw new NotSupportedException("The voice capture DSP processes a live stream.");
    }

    public override long Length => 0;

    protected override WaveFormat GetInputFormat() => _source.WaveFormat;

    protected override WaveFormat GetOutputFormat() => _outputFormat;

    protected override int GetInputData(ref byte[] inputDataBuffer, int requested)
    {
        if (inputDataBuffer == null || inputDataBuffer.Length < requested)
        {
            inputDataBuffer = new byte[requested];
        }

        return _source.Read(inputDataBuffer, 0, requested);
    }

    protected override MediaObject CreateMediaObject(WaveFormat inputFormat, WaveFormat outputFormat)
    {
        var comType = Type.GetTypeFromCLSID(ClsidVoiceCaptureDsp, throwOnError: true)!;
        object instance = Activator.CreateInstance(comType)
                          ?? throw new NotSupportedException("The Voice Capture DSP is not available.");

        IntPtr unknown = Marshal.GetIUnknownForObject(instance);
        try
        {
            // Configure before setting media types, in the order the documentation requires:
            // filter mode, system mode, then feature mode before the individual features.
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(unknown, in IidPropertyStore, out IntPtr storePointer));
            using (var store = new PropertyStore(storePointer))
            {
                store.SetValue(DmoSourceModeKey, BoolValue(false));
                store.SetValue(SystemModeKey, IntValue(SingleChannelNsAgc));
                store.SetValue(FeatureModeKey, BoolValue(true));
                store.SetValue(NoiseSuppressionKey, IntValue(_noiseSuppression ? 1 : 0));
                store.SetValue(AutomaticGainControlKey, BoolValue(_automaticGainControl));
            }

            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(unknown, in IidMediaObject, out IntPtr mediaObjectPointer));
            var mediaObject = new MediaObject(mediaObjectPointer);
            mediaObject.SetInputType(0, inputFormat);
            mediaObject.SetOutputType(0, outputFormat);
            return mediaObject;
        }
        finally
        {
            Marshal.Release(unknown);
            Marshal.ReleaseComObject(instance);
        }
    }

    // VT_BOOL must hold VARIANT_TRUE (-1) / VARIANT_FALSE (0). CSCore's BoolValue setter stores 1 for true,
    // which the DSP rejects with MF_E_PROPERTY_VALUE_OUT_OF_RANGE (0xC00D6D6B), so set the raw value.
    private static PropertyVariant BoolValue(bool value) => new() { DataType = VarEnum.VT_BOOL, IValue = (short)(value ? -1 : 0) };

    private static PropertyVariant IntValue(int value) => new() { DataType = VarEnum.VT_I4, IntValue = value };

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _source.Dispose();
        }

        base.Dispose(disposing);
    }
}
