using AI.BackEnds.DSP.NWaves.Audio.Interfaces;
using AI.BackEnds.DSP.NWaves.Signals;
using AI.DSP.IO;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AI.BackEnds.DSP.NWaves.Audio
{
    /// <summary>
    /// Wav файл — адаптер на канон <see cref="WavFile"/>: разбор и запись RIFF живут только там.
    /// </summary>
    [Obsolete("Используйте AI.DSP.IO.WavFile.Read / Write (реестр № 63).")]
    [Serializable]
    public class WaveFile : IAudioContainer
    {
        /// <summary>
        /// Сигналы со всех каналов (1 — моно, 2 — стерео).
        /// </summary>
        public List<DiscreteSignal> Signals { get; }

        /// <summary>
        /// Структура Wav заголовка
        /// </summary>
        public WaveFormat WaveFmt { get; }

        /// <summary>
        /// Поддерживаемые разрядности
        /// </summary>
        public short[] SupportedBitDepths = { 8, 16, 24, 32 };

        /// <summary>
        /// Читает WAV из потока (см. <see cref="WavFile.Read"/>).
        /// </summary>
        /// <param name="waveStream">Поток с файлом WAV</param>
        /// <param name="normalized">Нормировать отсчёты к [−1, 1)</param>
        public WaveFile(Stream waveStream, bool normalized = true)
        {
            WavAudio audio = WavFile.Read(waveStream, normalized);

            Signals = audio.Channels.Select(channel => new DiscreteSignal(audio.SampleRate, channel)).ToList();
            WaveFmt = Format(audio.IsFloat ? (short)3 : (short)1, Signals.Count, audio.SampleRate, audio.BitsPerSample);
        }

        /// <summary>
        /// WAV из сигналов одинаковой длины и частоты.
        /// </summary>
        /// <param name="signals">Сигналы каналов</param>
        /// <param name="bitsPerSample">Разрядность: 8, 16, 24 или 32</param>
        public WaveFile(IList<DiscreteSignal> signals, short bitsPerSample = 16)
        {
            if (signals == null || !signals.Any())
            {
                throw new ArgumentException("Должен быть как минимум один сигнал");
            }

            int samplingRate = signals[0].SamplingRate;

            if (signals.Any(s => s.SamplingRate != samplingRate))
            {
                throw new ArgumentException("Сигналы должны быть дискретизированы с одинаковой частотой дискретизации");
            }

            WaveFmt = Format(1, signals.Count, samplingRate, bitsPerSample);
            Signals = signals.ToList();
        }

        /// <summary>
        /// WAV из одного сигнала (моно).
        /// </summary>
        /// <param name="signal">Сигнал</param>
        /// <param name="bitsPerSample">Разрядность: 8, 16, 24 или 32</param>
        public WaveFile(DiscreteSignal signal, short bitsPerSample = 16) : this(new[] { signal }, bitsPerSample)
        {
        }

        /// <summary>
        /// Пишет WAV PCM в поток (см. <see cref="WavFile.Write"/>).
        /// </summary>
        /// <param name="waveStream">Поток назначения</param>
        /// <param name="normalized">Отсчёты нормированы к [−1, 1)</param>
        public void SaveTo(Stream waveStream, bool normalized = true) =>
            WavFile.Write(waveStream, Signals.Select(s => s.Samples).ToArray(), WaveFmt.SamplingRate, WaveFmt.BitsPerSample, normalized);

        private static WaveFormat Format(short audioFormat, int channels, int rate, int bits) => new()
        {
            AudioFormat = audioFormat,
            ChannelCount = (short)channels,
            SamplingRate = rate,
            BitsPerSample = (short)bits,
            Align = (short)(channels * bits / 8),
            ByteRate = rate * channels * bits / 8,
        };

        /// <summary>
        /// Легенда индексов:
        /// 
        ///     waveFile[Channels.Left] -> waveFile.Signals[0]
        ///     waveFile[Channels.Right] -> waveFile.Signals[1]
        ///     waveFile[Channels.Average] -> returns channel-averaged (Новый) signal
        ///     waveFile[Channels.Interleave] -> Возвращает чередующийся (Новый) сигнал
        /// 
        /// </summary>
        /// <param name="channel">Перечисление каналов</param>
        /// <returns>Сигнал из канала или чередующийся сигнал</returns>
        public DiscreteSignal this[Channels channel]
        {
            get
            {
                if (channel != Channels.Interleave && channel != Channels.Sum && channel != Channels.Average)
                {
                    return Signals[(int)channel];
                }

                // in case of averaging or interleaving first check if our signal is mono

                if (WaveFmt.ChannelCount == 1)
                {
                    return Signals[0];
                }

                int length = Signals[0].Length;

                // 1) SUMMING

                if (channel == Channels.Sum)
                {
                    float[] sumSamples = new float[length];

                    for (int i = 0; i < sumSamples.Length; i++)
                    {
                        for (int j = 0; j < Signals.Count; j++)
                        {
                            sumSamples[i] += Signals[j][i];
                        }
                    }

                    return new DiscreteSignal(WaveFmt.SamplingRate, sumSamples);
                }

                // 2) AVERAGING

                if (channel == Channels.Average)
                {
                    float[] avgSamples = new float[length];

                    for (int i = 0; i < avgSamples.Length; i++)
                    {
                        for (int j = 0; j < Signals.Count; j++)
                        {
                            avgSamples[i] += Signals[j][i];
                        }
                        avgSamples[i] /= Signals.Count;
                    }

                    return new DiscreteSignal(WaveFmt.SamplingRate, avgSamples);
                }

                // 3) if it ain't mono, we start ACTUALLY interleaving:

                float[] samples = new float[WaveFmt.ChannelCount * length];

                int idx = 0;
                for (int i = 0; i < length; i++)
                {
                    for (int j = 0; j < WaveFmt.ChannelCount; j++)
                    {
                        samples[idx++] = Signals[j][i];
                    }
                }

                return new DiscreteSignal(WaveFmt.SamplingRate, samples);
            }
        }
    }
}
