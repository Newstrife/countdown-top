using System;
using System.IO;
using System.Media;
using System.Threading;
using System.Threading.Tasks;

namespace CountdownTop
{
    /// <summary>提示音：直接在内存中合成一段上行的三音铃声，不依赖任何外部音频文件。</summary>
    internal sealed class ChimePlayer
    {
        private const int SampleRate = 44100;

        private readonly MemoryStream _stream;
        private readonly SoundPlayer _player;

        public ChimePlayer()
        {
            _stream = new MemoryStream(BuildWave());
            _player = new SoundPlayer(_stream);
            try { _player.Load(); }
            catch (Exception) { }
        }

        public void Play()
        {
            try
            {
                _player.Play();
            }
            catch (Exception)
            {
                FallbackBeep();
            }
        }

        public void Stop()
        {
            try { _player.Stop(); }
            catch (Exception) { }
        }

        private static void FallbackBeep()
        {
            try
            {
                Task.Factory.StartNew(delegate
                {
                    try
                    {
                        Console.Beep(880, 180);
                        Thread.Sleep(80);
                        Console.Beep(1175, 260);
                    }
                    catch (Exception) { }
                });
            }
            catch (Exception) { }
        }

        internal static byte[] BuildWave()
        {
            int count = (int)(SampleRate * 1.15);
            var samples = new float[count];
            AddTone(samples, 880.00, 0.00, 0.60, 0.34);
            AddTone(samples, 1108.73, 0.17, 0.60, 0.30);
            AddTone(samples, 1318.51, 0.34, 0.75, 0.30);

            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms))
            {
                int dataBytes = count * 2;
                bw.Write(new byte[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F' });
                bw.Write(36 + dataBytes);
                bw.Write(new byte[] { (byte)'W', (byte)'A', (byte)'V', (byte)'E' });
                bw.Write(new byte[] { (byte)'f', (byte)'m', (byte)'t', (byte)' ' });
                bw.Write(16);
                bw.Write((short)1);              // PCM
                bw.Write((short)1);              // 单声道
                bw.Write(SampleRate);
                bw.Write(SampleRate * 2);        // 每秒字节数
                bw.Write((short)2);              // 块对齐
                bw.Write((short)16);             // 位深
                bw.Write(new byte[] { (byte)'d', (byte)'a', (byte)'t', (byte)'a' });
                bw.Write(dataBytes);

                for (int i = 0; i < count; i++)
                {
                    float v = samples[i];
                    if (v > 1f) v = 1f;
                    if (v < -1f) v = -1f;
                    bw.Write((short)(v * 32767f));
                }

                bw.Flush();
                return ms.ToArray();
            }
        }

        private static void AddTone(float[] buffer, double frequency, double startSecond, double durationSecond, double amplitude)
        {
            int start = (int)(startSecond * SampleRate);
            int length = (int)(durationSecond * SampleRate);
            int attack = (int)(SampleRate * 0.004);

            for (int i = 0; i < length; i++)
            {
                int index = start + i;
                if (index >= buffer.Length) break;

                double t = (double)i / SampleRate;
                double envelope = Math.Exp(-t * 7.0);
                if (i < attack) envelope *= (double)i / attack;
                buffer[index] += (float)(amplitude * envelope * Math.Sin(2.0 * Math.PI * frequency * t));
            }
        }
    }
}
