using AI.DSP.IO;
using AI.Script.Hosting;
using AI.Script.Runtime;
using AI.Script.Semantics;

namespace AI.Script.Media;

/// <summary>
/// WAV своим кодом: формат открытый и простой, и декодер хоста для него не нужен.
/// </summary>
/// <remarks>Разбор и запись — канон <see cref="WavFile"/> из <c>AI.DSP.IO</c>: второго разборщика RIFF нет (реестр № 63).</remarks>
internal static class Wav
{
    public static ScriptAudio Read(byte[] bytes, string source)
    {
        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            WavAudio audio = WavFile.Read(stream);

            return new ScriptAudio(audio.Channels, audio.SampleRate);
        }
        catch (Exception error) when (error is not ScriptError)
        {
            throw new ScriptError(
                DiagnosticCodes.BadFileFormat,
                $"{source}: не WAV либо формат не поддержан ({error.Message})",
                "читаются WAV PCM с отсчетами 8, 16, 24 и 32 бита и IEEE float 32 бита");
        }
    }

    /// <summary>Моно WAV, 16 бит.</summary>
    /// <remarks>Отсчеты ограничиваются полной шкалой в каноне: громкий 1.0 не переходит в -1.</remarks>
    public static byte[] Write(float[] samples, int rate)
    {
        using var stream = new MemoryStream();

        WavFile.Write(stream, [samples], rate);

        return stream.ToArray();
    }
}
