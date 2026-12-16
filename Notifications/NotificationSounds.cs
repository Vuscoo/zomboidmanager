using System.Media;
using System.Text;

namespace ZomboidManager;

/// <summary>
/// Short notification tones. They are synthesized, so no audio files have to be shipped.
/// </summary>
public static class NotificationSounds
{
    private const int SampleRate = 44100;

    private readonly record struct Note(double Frequency, double StartSeconds, double Volume);

    private static readonly Lazy<SoundPlayer> Online = new(() => CreatePlayer(BuildOnlineWav()));
    private static readonly Lazy<SoundPlayer> Crash = new(() => CreatePlayer(BuildCrashWav()));

    public static void PlayOnline() => Play(Online);

    public static void PlayCrash() => Play(Crash);

    /// <summary>A bright bell with a soft fifth above it.</summary>
    internal static byte[] BuildOnlineWav() => BuildWav(
        [new Note(1318.5, 0, 0.42), new Note(1975.5, 0.09, 0.26)],
        lengthSeconds: 1.1,
        decayPerSecond: 5.5);

    /// <summary>Two low, falling tones.</summary>
    internal static byte[] BuildCrashWav() => BuildWav(
        [new Note(330, 0, 0.5), new Note(233, 0.24, 0.55)],
        lengthSeconds: 1.1,
        decayPerSecond: 5);

    private static byte[] BuildWav(Note[] notes, double lengthSeconds, double decayPerSecond)
    {
        int sampleCount = (int)(SampleRate * lengthSeconds);
        int dataLength = sampleCount * sizeof(short);
        using var stream = new MemoryStream(44 + dataLength);
        using (var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true))
        {
            writer.Write("RIFF"u8);
            writer.Write(36 + dataLength);
            writer.Write("WAVEfmt "u8);
            writer.Write(16);
            writer.Write((short)1); // PCM
            writer.Write((short)1); // mono
            writer.Write(SampleRate);
            writer.Write(SampleRate * sizeof(short));
            writer.Write((short)sizeof(short));
            writer.Write((short)16);
            writer.Write("data"u8);
            writer.Write(dataLength);

            for (int i = 0; i < sampleCount; i++)
            {
                double time = (double)i / SampleRate;
                double value = 0;
                foreach (Note note in notes)
                {
                    double age = time - note.StartSeconds;
                    if (age < 0)
                        continue;

                    double phase = 2 * Math.PI * note.Frequency * age;
                    // The short attack avoids a click; the overtone makes it sound like a bell.
                    double envelope = Math.Min(1, age / 0.004) * Math.Exp(-decayPerSecond * age);
                    value += note.Volume * envelope * (Math.Sin(phase) + 0.25 * Math.Sin(2 * phase));
                }

                double fadeOut = Math.Min(1, (lengthSeconds - time) / 0.03);
                writer.Write((short)(Math.Clamp(value * fadeOut, -1, 1) * short.MaxValue));
            }
        }

        return stream.ToArray();
    }

    private static SoundPlayer CreatePlayer(byte[] wav)
    {
        var player = new SoundPlayer(new MemoryStream(wav));
        player.Load();
        return player;
    }

    private static void Play(Lazy<SoundPlayer> player)
    {
        try
        {
            player.Value.Play();
        }
        catch
        {
            // No audio device must never affect server handling.
        }
    }
}
