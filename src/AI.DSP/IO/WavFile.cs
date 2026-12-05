using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace AI.DSP.IO;

/// <summary>
/// Звук из WAV: каналы отсчётов и частота дискретизации.
/// </summary>
/// <param name="Channels">Каналы одинаковой длины.</param>
/// <param name="SampleRate">Частота дискретизации, Гц.</param>
/// <param name="BitsPerSample">Разрядность отсчёта в файле.</param>
/// <param name="IsFloat">Отсчёты в файле — числа IEEE с плавающей точкой, а не целые PCM.</param>
public sealed record WavAudio(float[][] Channels, int SampleRate, int BitsPerSample, bool IsFloat = false)
{
    /// <summary>Число отсчётов в канале.</summary>
    public int Length => Channels.Length == 0 ? 0 : Channels[0].Length;
}

/// <summary>
/// Чтение и запись WAV (RIFF): единственный разборщик формата в библиотеке (реестр № 63).
/// </summary>
/// <remarks>
/// Читаются PCM 8, 16, 24 и 32 бита и IEEE float 32 бита, в том числе с заголовком WAVE_FORMAT_EXTENSIBLE.
/// Нормированные отсчёты лежат в [−1, 1): целое делится на полную шкалу (128, 32768, 2²³, 2³¹); без нормировки
/// отсчёт — целый код со знаком (8 бит — со сдвигом на 128, как в файле). При записи нормированный отсчёт
/// ограничивается полной шкалой: иначе 1.0 переходит через край и становится −1, щелчком на пике.
/// </remarks>
public static class WavFile
{
    /// <summary>Разрядности, которые читаются и пишутся.</summary>
    public static IReadOnlyList<int> SupportedBitDepths { get; } = [8, 16, 24, 32];

    private const short Pcm = 1;
    private const short IeeeFloat = 3;
    private const short Extensible = unchecked((short)0xFFFE);

    /// <summary>Читает WAV из потока.</summary>
    /// <param name="stream">Поток с файлом WAV; остаётся открытым.</param>
    /// <param name="normalized">Нормировать отсчёты к [−1, 1).</param>
    /// <exception cref="FormatException">Не RIFF/WAVE, нет блока fmt или data, либо формат не поддержан.</exception>
    public static WavAudio Read(Stream stream, bool normalized = true)
    {
        ArgumentNullException.ThrowIfNull(stream);

        using var reader = new BinaryReader(stream, Encoding.ASCII, leaveOpen: true);

        if (Tag(reader) != "RIFF") throw new FormatException("Не RIFF: нет метки «RIFF» в начале файла");

        _ = reader.ReadInt32();

        if (Tag(reader) != "WAVE") throw new FormatException("Не WAVE: нет метки «WAVE» после RIFF");

        short format = 0, channels = 0, bits = 0;
        int rate = 0;
        bool haveFormat = false;

        while (true)
        {
            if (stream.Length - stream.Position < 8) throw new FormatException(haveFormat ? "Нет блока data" : "Нет блока fmt");

            string id = Tag(reader);
            int size = reader.ReadInt32();
            long next = stream.Position + size + (size & 1);

            if (id == "fmt ")
            {
                format = reader.ReadInt16();
                channels = reader.ReadInt16();
                rate = reader.ReadInt32();
                _ = reader.ReadInt32();
                _ = reader.ReadInt16();
                bits = reader.ReadInt16();

                if (format == Extensible && size >= 40)
                {
                    _ = reader.ReadInt16();
                    _ = reader.ReadInt16();
                    _ = reader.ReadInt32();
                    format = reader.ReadInt16();
                }

                haveFormat = true;
            }
            else if (id == "data")
            {
                if (!haveFormat) throw new FormatException("Блок data раньше блока fmt");

                return ReadSamples(reader, format, channels, rate, bits, size, normalized);
            }

            stream.Position = Math.Min(next, stream.Length);
        }
    }

    /// <summary>Пишет WAV PCM в поток.</summary>
    /// <param name="stream">Поток назначения; остаётся открытым.</param>
    /// <param name="channels">Каналы одинаковой длины.</param>
    /// <param name="sampleRate">Частота дискретизации, Гц.</param>
    /// <param name="bitsPerSample">Разрядность: 8, 16, 24 или 32.</param>
    /// <param name="normalized">Отсчёты нормированы к [−1, 1) (иначе — целые коды, как отдаёт <see cref="Read"/>).</param>
    public static void Write(Stream stream, IReadOnlyList<float[]> channels, int sampleRate, int bitsPerSample = 16, bool normalized = true)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(channels);

        if (channels.Count == 0) throw new ArgumentException("Нужен хотя бы один канал", nameof(channels));

        int length = channels[0].Length;

        if (channels.Any(c => c.Length != length)) throw new ArgumentException("Каналы должны быть одной длины", nameof(channels));
        if (!SupportedBitDepths.Contains(bitsPerSample)) throw new ArgumentException($"Разрядность {bitsPerSample} не поддержана: только {string.Join(", ", SupportedBitDepths)}", nameof(bitsPerSample));
        if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate), "Частота дискретизации должна быть положительной");

        int bytes = bitsPerSample / 8;
        int align = channels.Count * bytes;
        int dataSize = length * align;
        double scale = FullScale(bitsPerSample);

        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);

        writer.Write("RIFF"u8);
        writer.Write(36 + dataSize);
        writer.Write("WAVE"u8);
        writer.Write("fmt "u8);
        writer.Write(16);
        writer.Write(Pcm);
        writer.Write((short)channels.Count);
        writer.Write(sampleRate);
        writer.Write(sampleRate * align);
        writer.Write((short)align);
        writer.Write((short)bitsPerSample);
        writer.Write("data"u8);
        writer.Write(dataSize);

        for (int i = 0; i < length; i++)
        {
            for (int j = 0; j < channels.Count; j++)
            {
                double code = normalized ? Math.Round(channels[j][i] * scale) : channels[j][i];
                long value = (long)Math.Clamp(code, -scale, scale - 1);

                switch (bitsPerSample)
                {
                    case 8: writer.Write((byte)(value + 128)); break;
                    case 16: writer.Write((short)value); break;
                    case 24:
                        writer.Write((byte)value);
                        writer.Write((byte)(value >> 8));
                        writer.Write((byte)(value >> 16));
                        break;
                    default: writer.Write((int)value); break;
                }
            }
        }
    }

    private static WavAudio ReadSamples(BinaryReader reader, short format, short channelCount, int rate, short bits, int dataSize, bool normalized)
    {
        bool isFloat = format == IeeeFloat;

        if (format != Pcm && !isFloat) throw new FormatException($"Формат WAV {format} не поддержан: читаются PCM и IEEE float");
        if (isFloat && bits != 32) throw new FormatException($"IEEE float {bits} бит не поддержан: читается 32 бита");
        if (!SupportedBitDepths.Contains(bits)) throw new FormatException($"Разрядность {bits} не поддержана: только {string.Join(", ", SupportedBitDepths)}");
        if (channelCount <= 0) throw new FormatException("В заголовке нет каналов");

        int bytes = bits / 8;
        long available = reader.BaseStream.Length - reader.BaseStream.Position;
        int length = (int)(Math.Min(dataSize, available) / (bytes * channelCount));
        double scale = FullScale(bits);
        float[][] channels = [.. Enumerable.Range(0, channelCount).Select(_ => new float[length])];

        for (int i = 0; i < length; i++)
        {
            for (int j = 0; j < channelCount; j++)
            {
                double code = bits switch
                {
                    8 => reader.ReadByte() - 128,
                    16 => reader.ReadInt16(),
                    24 => (reader.ReadByte() | (reader.ReadByte() << 8) | ((sbyte)reader.ReadByte() << 16)),
                    _ when isFloat => reader.ReadSingle() * scale,
                    _ => reader.ReadInt32(),
                };

                channels[j][i] = (float)(normalized ? code / scale : code);
            }
        }

        return new WavAudio(channels, rate, bits, isFloat);
    }

    private static double FullScale(int bits) => Math.Pow(2, bits - 1);

    private static string Tag(BinaryReader reader) => Encoding.ASCII.GetString(reader.ReadBytes(4));
}
