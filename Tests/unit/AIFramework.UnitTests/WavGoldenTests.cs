using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using AI.DSP.IO;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// WAV (реестр № 63): канон <see cref="WavFile"/> вместо разборщика из остатка NWaves. Эталон — Golden/wav.json из
/// Tools/MathGolden/export_wav_golden.py (scipy.io.wavfile и модуль wave).
/// </summary>
public sealed class WavGoldenTests
{
    private static readonly JsonElement Golden =
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Golden", "wav.json"))).RootElement;

    private static JsonElement Case(string name) =>
        Golden.GetProperty("cases").EnumerateArray().Single(e => e.GetProperty("name").GetString() == name);

    private static byte[] Bytes(JsonElement c) => Convert.FromBase64String(c.GetProperty("bytes").GetString()!);

    private static double[][] Codes(JsonElement c) =>
        [.. c.GetProperty("codes").EnumerateArray().Select(ch => ch.EnumerateArray().Select(v => v.GetDouble()).ToArray())];

    public static TheoryData<string> Names() => ["pcm8", "pcm16_stereo", "pcm24", "pcm32", "float32", "pcm16_list_chunk"];

    [Theory]
    [MemberData(nameof(Names))]
    public void Read_MatchesScipy(string name)
    {
        JsonElement c = Case(name);
        double[][] expected = Codes(c);
        int bits = c.GetProperty("bits").GetInt32();
        double scale = Math.Pow(2, bits - 1);

        WavAudio audio = WavFile.Read(new MemoryStream(Bytes(c)));

        Assert.Equal(Golden.GetProperty("rate").GetInt32(), audio.SampleRate);
        Assert.Equal(bits, audio.BitsPerSample);
        Assert.Equal(c.GetProperty("float").GetBoolean(), audio.IsFloat);
        Assert.Equal(expected.Length, audio.Channels.Length);

        for (int j = 0; j < expected.Length; j++)
        {
            Assert.Equal(expected[j].Length, audio.Length);

            for (int i = 0; i < audio.Length; i++)
                Assert.Equal(expected[j][i] / scale, audio.Channels[j][i], 1e-6);
        }
    }

    /// <summary>Запись PCM побайтово совпадает с scipy.io.wavfile.write.</summary>
    [Theory]
    [InlineData("pcm8")]
    [InlineData("pcm16_stereo")]
    [InlineData("pcm32")]
    public void Write_ByteIdenticalToScipy(string name)
    {
        JsonElement c = Case(name);
        float[][] codes = [.. Codes(c).Select(ch => ch.Select(v => (float)v).ToArray())];
        using var stream = new MemoryStream();

        // 32 бита: float не держит 31 значащий бит, поэтому через нормированные отсчёты в double не идём — сверяем 8 и 16 бит
        // побайтово, а 32 — по прочитанным обратно кодам.
        WavFile.Write(stream, codes, Golden.GetProperty("rate").GetInt32(), c.GetProperty("bits").GetInt32(), normalized: false);

        if (name == "pcm32")
        {
            stream.Position = 0;
            WavAudio back = WavFile.Read(stream, normalized: false);

            Assert.Equal(codes[0], back.Channels[0]);
            Assert.Equal(Bytes(c).Length, stream.Length);
        }
        else
        {
            Assert.Equal(Bytes(c), stream.ToArray());
        }
    }

    /// <summary>Нормированный 1.0 ограничивается полной шкалой, а не переходит в −1 (щелчок на пике).</summary>
    [Fact]
    public void Write_ClampsFullScale()
    {
        using var stream = new MemoryStream();

        WavFile.Write(stream, [[1f, -1f, 2f, 0.5f]], 8000);
        stream.Position = 0;

        float[] back = WavFile.Read(stream, normalized: false).Channels[0];

        Assert.Equal([32767f, -32768f, 32767f, 16384f], back);
    }

    [Fact]
    public void Read_NotRiff_Throws() =>
        Assert.Throws<FormatException>(() => WavFile.Read(new MemoryStream("not a wave file at all"u8.ToArray())));
}
