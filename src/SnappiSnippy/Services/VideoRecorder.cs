using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Media.Core;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;
using Windows.Storage.Streams;
using static SnappiSnippy.Services.NativeMethods;

namespace SnappiSnippy.Services;

/// <summary>
/// Records a screen region to an H.264 MP4 (no audio). Frames are grabbed on demand while Windows' encoder
/// pulls samples, so the frame rate adapts to what the machine can keep up with.
/// </summary>
public sealed class VideoRecorder : IDisposable
{
    private const int MaxDimension = 4096;
    private const int MaxPixels = 4096 * 2304;

    private readonly ScreenCaptureService _capture;
    private readonly Rectangle _region; // even-sized, physical virtual-screen pixels
    private readonly bool _includeCursor;
    private readonly int _fps;
    private readonly Bitmap _frame;
    private readonly Graphics _graphics;
    private readonly byte[] _bytes;
    private readonly Stopwatch _clock = new();
    private readonly TimeSpan _frameInterval;

    private volatile bool _stopRequested;
    private Exception? _error;
    private Task? _transcode;
    private TimeSpan _nextFrameTime;

    public string Path { get; }
    public TimeSpan Elapsed => _clock.Elapsed;

    /// <summary>The first recorded frame, used as the thumbnail in the toast. Valid after <see cref="StopAsync"/>.</summary>
    public Bitmap? FirstFrame { get; private set; }

    public VideoRecorder(ScreenCaptureService capture, Rectangle region, bool includeCursor, string path, int fps = 30)
    {
        // H.264 needs even dimensions.
        int w = region.Width & ~1;
        int h = region.Height & ~1;
        if (w < 16 || h < 16)
            throw new InvalidOperationException("The selected area is too small to record.");
        if (w > MaxDimension || h > MaxDimension || w * h > MaxPixels)
            throw new InvalidOperationException(
                $"The selected area ({w}×{h}) is too large to record. Choose a smaller area or a smaller screen.");

        _capture = capture;
        _region = new Rectangle(region.X, region.Y, w, h);
        _includeCursor = includeCursor;
        _fps = fps;
        _frameInterval = TimeSpan.FromSeconds(1.0 / fps);
        Path = System.IO.Path.GetFullPath(path); // the WinRT file APIs reject forward slashes

        _frame = new Bitmap(w, h, PixelFormat.Format32bppRgb);
        _graphics = Graphics.FromImage(_frame);
        _bytes = new byte[w * h * 4];
    }

    /// <summary>Opens the output file and starts encoding. Recording runs until <see cref="StopAsync"/>.</summary>
    public async Task StartAsync()
    {
        File.Create(Path).Dispose();
        var file = await StorageFile.GetFileFromPathAsync(Path);
        var stream = await file.OpenAsync(FileAccessMode.ReadWrite);

        try
        {
            var props = VideoEncodingProperties.CreateUncompressed(
                MediaEncodingSubtypes.Bgra8, (uint)_region.Width, (uint)_region.Height);
            props.FrameRate.Numerator = (uint)_fps;
            props.FrameRate.Denominator = 1;
            props.PixelAspectRatio.Numerator = 1;
            props.PixelAspectRatio.Denominator = 1;

            var source = new MediaStreamSource(new VideoStreamDescriptor(props))
            {
                BufferTime = TimeSpan.Zero,
                CanSeek = false,
            };
            source.Starting += (_, e) => e.Request.SetActualStartPosition(TimeSpan.Zero);
            source.SampleRequested += OnSampleRequested;

            var profile = MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD1080p);
            profile.Audio = null;
            profile.Video.Width = (uint)_region.Width;
            profile.Video.Height = (uint)_region.Height;
            profile.Video.FrameRate.Numerator = (uint)_fps;
            profile.Video.FrameRate.Denominator = 1;
            profile.Video.Bitrate = (uint)Math.Clamp(_region.Width * _region.Height * _fps * 0.09, 2_000_000, 25_000_000);

            var transcoder = new MediaTranscoder { HardwareAccelerationEnabled = true };
            var prepared = await transcoder.PrepareMediaStreamSourceTranscodeAsync(source, stream, profile);
            if (!prepared.CanTranscode)
                throw new InvalidOperationException($"Windows cannot encode this video: {prepared.FailureReason}.");

            _transcode = RunAsync(prepared, stream);
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    private static async Task RunAsync(PrepareTranscodeResult prepared, IRandomAccessStream stream)
    {
        try { await prepared.TranscodeAsync(); }
        finally { stream.Dispose(); }
    }

    /// <summary>Ends the recording and waits until the MP4 file is complete.</summary>
    public async Task StopAsync()
    {
        _stopRequested = true;
        if (_transcode is not null)
        {
            try { await _transcode; }
            catch (Exception ex) { _error ??= ex; }
        }
        if (_error is not null)
            throw new InvalidOperationException($"Recording failed: {_error.Message}", _error);
    }

    // Called on an encoder thread whenever it wants the next frame.
    private void OnSampleRequested(MediaStreamSource sender, MediaStreamSourceSampleRequestedEventArgs args)
    {
        if (_stopRequested)
        {
            args.Request.Sample = null; // end of stream: the encoder finalises the file
            return;
        }

        try
        {
            if (!_clock.IsRunning) _clock.Start();

            // Pace to the target frame rate using a fixed schedule, so the time the capture itself takes
            // does not stretch the frame interval.
            var wait = _nextFrameTime - _clock.Elapsed;
            if (wait > TimeSpan.Zero) PreciseWait(wait);

            var time = _clock.Elapsed;
            _capture.CaptureRegion(_graphics, _region, _includeCursor);

            _nextFrameTime += _frameInterval;
            if (_nextFrameTime < _clock.Elapsed)
                _nextFrameTime = _clock.Elapsed; // fell behind: drop frames rather than try to catch up

            var data = _frame.LockBits(new Rectangle(0, 0, _frame.Width, _frame.Height),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            try
            {
                // The encoder reads the buffer bottom-up (like a Windows DIB), so copy the rows in reverse
                // order. Copying them top-down produces an upside-down video.
                int rowBytes = _frame.Width * 4;
                for (int y = 0; y < _frame.Height; y++)
                    Marshal.Copy(data.Scan0 + (_frame.Height - 1 - y) * data.Stride, _bytes, y * rowBytes, rowBytes);
            }
            finally { _frame.UnlockBits(data); }

            FirstFrame ??= (Bitmap)_frame.Clone();

            var buffer = new Windows.Storage.Streams.Buffer((uint)_bytes.Length);
            _bytes.CopyTo(0, buffer, 0, _bytes.Length);
            buffer.Length = (uint)_bytes.Length;

            var sample = MediaStreamSample.CreateFromBuffer(buffer, time);
            sample.Duration = _frameInterval;
            args.Request.Sample = sample;
        }
        catch (Exception ex)
        {
            _error = ex;
            _stopRequested = true;
            args.Request.Sample = null;
        }
    }

    /// <summary>
    /// Sleeps with ~1 ms accuracy. Thread.Sleep follows the system timer tick (15.6 ms), which would round a
    /// 33 ms frame interval up to ~50 ms and cap the recording at 20 fps.
    /// </summary>
    private static void PreciseWait(TimeSpan duration)
    {
        IntPtr timer = CreateWaitableTimerExW(IntPtr.Zero, null, CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TIMER_ALL_ACCESS);
        if (timer == IntPtr.Zero)
        {
            Thread.Sleep(duration); // older Windows: fall back to the coarse sleep
            return;
        }

        try
        {
            long due = -duration.Ticks; // negative = relative time, in 100 ns units
            if (SetWaitableTimer(timer, ref due, 0, IntPtr.Zero, IntPtr.Zero, false))
                WaitForSingleObject(timer, 0xFFFFFFFF);
            else
                Thread.Sleep(duration);
        }
        finally
        {
            CloseHandle(timer);
        }
    }

    public void Dispose()
    {
        _stopRequested = true;
        _graphics.Dispose();
        _frame.Dispose();
        FirstFrame?.Dispose();
        FirstFrame = null;
    }
}
