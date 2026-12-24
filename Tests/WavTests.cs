using Xunit;

namespace Novasnap.Tests;

public sealed class WavTests
{
    private static Wav.Pcm Stereo(int rate, params short[] samples) => new(rate, 2, samples);

    [Fact]
    public void WriteThenRead()
    {
        var p = Stereo(44100, 100, -100, 32767, -32768);
        var wav = Wav.Write(p, 100);
        Assert.Equal(44 + 8, wav.Length);
        var r = Wav.Read(wav);
        Assert.Equal((44100, 2), (r.Rate, r.Channels));
        Assert.Equal(p.Samples, r.Samples);
    }

    [Fact]
    public void VolumeScalesSamples()
    {
        var p = Stereo(1000, 1000, -1000);
        Assert.Equal(new short[] { 500, -500 }, Wav.Read(Wav.Write(p, 50)).Samples);
        Assert.Equal(new short[] { 0, 0 }, Wav.Read(Wav.Write(p, 0)).Samples);
        Assert.Equal(new short[] { 1000, -1000 }, Wav.Read(Wav.Write(p, 999)).Samples);
    }

    [Fact]
    public void TrimCutsLeadingSilence()
    {
        // 1 秒 = 1000 標本。先頭の 500 標本は小さな雑音だけ
        var samples = new short[1200 * 2];
        for (int i = 0; i < 500 * 2; i++) samples[i] = 5;
        for (int i = 500 * 2; i < samples.Length; i++) samples[i] = 8000;
        var r = Wav.Trim(Stereo(1000, samples), 10);
        // 2ms（2 標本）手前から
        Assert.Equal((1200 - 498) * 2, r.Samples.Length);
        Assert.Equal(new short[] { 5, 5, 5, 5, 8000 }, r.Samples[..5]);
    }

    [Fact]
    public void TrimLimitsLength()
    {
        var samples = Enumerable.Repeat((short)8000, 3000).ToArray();
        var r = Wav.Trim(new Wav.Pcm(1000, 1, samples), 2);
        Assert.Equal(2000, r.Samples.Length);
        Assert.Equal(8000, r.Samples[0]);
        Assert.Equal(0, r.Samples[^1]);   // 打ち切った所は下げる
    }

    [Fact]
    public void TrimKeepsSilenceOnly() =>
        Assert.Equal(200, Wav.Trim(Stereo(1000, new short[200]), 10).Samples.Length);

    [Fact]
    public void ReadSkipsUnknownChunk()
    {
        var wav = Wav.Write(Stereo(8000, 1, 2), 100);
        // fmt と data の間に、長さが奇数の別の区切りを入れる（詰め物 1 バイト）
        var extra = new byte[] { (byte)'J', (byte)'U', (byte)'N', (byte)'K', 3, 0, 0, 0, 9, 9, 9, 0 };
        var mixed = wav[..36].Concat(extra).Concat(wav[36..]).ToArray();
        Assert.Equal(new short[] { 1, 2 }, Wav.Read(mixed).Samples);
    }

    [Fact]
    public void ReadRejectsOtherFormats()
    {
        Assert.Throws<InvalidDataException>(() => Wav.Read("not a wav file"u8.ToArray()));
        var wav = Wav.Write(Stereo(8000, 1, 2), 100);
        wav[34] = 24;   // 24bit
        Assert.Throws<InvalidDataException>(() => Wav.Read(wav));
        Assert.Throws<InvalidDataException>(() => Wav.Read(Wav.Write(Stereo(8000, 1, 2), 100)[..36]));
    }
}
