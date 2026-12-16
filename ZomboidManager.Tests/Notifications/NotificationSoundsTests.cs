using System.Text;

namespace ZomboidManager.Tests;

public class NotificationSoundsTests
{
    public static TheoryData<byte[]> Sounds => new(
        NotificationSounds.BuildOnlineWav(),
        NotificationSounds.BuildCrashWav());

    [Theory]
    [MemberData(nameof(Sounds))]
    public void Wav_HasConsistentHeader_IsAudible_AndEndsSilently(byte[] wav)
    {
        Assert.Equal("RIFF", Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal(wav.Length - 8, BitConverter.ToInt32(wav, 4));
        Assert.Equal(wav.Length - 44, BitConverter.ToInt32(wav, 40));

        short[] samples = Enumerable.Range(0, (wav.Length - 44) / 2)
            .Select(index => BitConverter.ToInt16(wav, 44 + index * 2))
            .ToArray();
        int peak = samples.Max(sample => Math.Abs((int)sample));
        Assert.InRange(peak, 8000, short.MaxValue - 1);
        Assert.InRange(Math.Abs((int)samples[^1]), 0, 50);
    }
}
