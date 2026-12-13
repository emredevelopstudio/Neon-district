// looprec <out.wav> <seconds>: records what Windows plays on the default output device (WASAPI loopback).
// Sound 03.12.2026: lets Claude "listen" to the game (FMOD + Unity) and analyse it afterwards.
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorCom { }

[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceEnumerator
{
    int EnumAudioEndpoints(int dataFlow, int mask, out IntPtr devices);
    int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
}

[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDevice
{
    int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
}

[ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioClient
{
    int Initialize(int shareMode, int streamFlags, long bufferDuration, long periodicity, IntPtr format, IntPtr sessionGuid);
    int GetBufferSize(out uint frames);
    int GetStreamLatency(out long latency);
    int GetCurrentPadding(out uint padding);
    int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);
    int GetMixFormat(out IntPtr format);
    int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
    int Start();
    int Stop();
    int Reset();
    int SetEventHandle(IntPtr handle);
    int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
}

[ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioCaptureClient
{
    int GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong devicePosition, out ulong qpcPosition);
    int ReleaseBuffer(uint frames);
    int GetNextPacketSize(out uint frames);
}

static class Program
{
    static void Check(int hr, string what) { if (hr < 0) throw new Exception(what + " failed 0x" + hr.ToString("X8")); }

    static int Main(string[] args)
    {
        string path = args[0]; double seconds = double.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture);
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
        Check(enumerator.GetDefaultAudioEndpoint(0, 0, out var device), "endpoint");
        Guid iidClient = typeof(IAudioClient).GUID;
        Check(device.Activate(ref iidClient, 23, IntPtr.Zero, out object clientObj), "activate");
        var client = (IAudioClient)clientObj;
        Check(client.GetMixFormat(out IntPtr format), "mix format");
        int tag = Marshal.ReadInt16(format, 0), channels = Marshal.ReadInt16(format, 2), rate = Marshal.ReadInt32(format, 4), bits = Marshal.ReadInt16(format, 14);
        bool isFloat = tag == 3 || (tag == unchecked((short)0xFFFE) && bits == 32);
        Console.WriteLine($"mix: tag={tag} ch={channels} rate={rate} bits={bits} float={isFloat}");
        Check(client.Initialize(0, 0x00020000, 10_000_000, 0, format, IntPtr.Zero), "initialize");
        Guid iidCapture = typeof(IAudioCaptureClient).GUID;
        Check(client.GetService(ref iidCapture, out object captureObj), "capture service");
        var capture = (IAudioCaptureClient)captureObj;
        int frameBytes = channels * bits / 8;
        using var pcm = new MemoryStream();
        var clock = Stopwatch.StartNew();
        long written = 0;
        Check(client.Start(), "start");
        var stamp = File.CreateText(path + ".start.txt"); stamp.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff")); stamp.Close();
        var buffer = new byte[frameBytes * 48000];
        while (clock.Elapsed.TotalSeconds < seconds)
        {
            Thread.Sleep(10);
            while (true)
            {
                Check(capture.GetNextPacketSize(out uint next), "packet size");
                if (next == 0) break;
                Check(capture.GetBuffer(out IntPtr data, out uint frames, out uint flags, out _, out _), "get buffer");
                int bytes = (int)frames * frameBytes;
                if (buffer.Length < bytes) buffer = new byte[bytes];
                if ((flags & 2) != 0) Array.Clear(buffer, 0, bytes); else Marshal.Copy(data, buffer, 0, bytes);
                pcm.Write(buffer, 0, bytes); written += frames;
                Check(capture.ReleaseBuffer(frames), "release");
            }
            // Loopback delivers nothing while nothing plays: keep the timeline with silence.
            long expected = (long)(clock.Elapsed.TotalSeconds * rate) - rate / 5;
            if (expected > written) { var zero = new byte[(expected - written) * frameBytes]; pcm.Write(zero, 0, zero.Length); written = expected; }
        }
        client.Stop();
        // Write mono 16-bit (mean of channels) for analysis.
        byte[] raw = pcm.ToArray(); long n = raw.Length / frameBytes;
        using var w = new BinaryWriter(File.Create(path));
        w.Write("RIFF"u8.ToArray()); w.Write((int)(36 + n * 2)); w.Write("WAVEfmt "u8.ToArray()); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16); w.Write("data"u8.ToArray()); w.Write((int)(n * 2));
        for (long i = 0; i < n; i++)
        {
            double sum = 0;
            for (int c = 0; c < channels; c++)
            {
                int o = (int)(i * frameBytes + c * bits / 8);
                sum += isFloat ? BitConverter.ToSingle(raw, o) : BitConverter.ToInt16(raw, o) / 32768.0;
            }
            w.Write((short)Math.Clamp(sum / channels * 32767.0, -32768, 32767));
        }
        Console.WriteLine($"written {n / (double)rate:F1} s to {path}");
        return 0;
    }
}
