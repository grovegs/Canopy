using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Host.Tests.Video;

public sealed class VideoPaceTests
{
    private sealed class TestTimeProvider : TimeProvider
    {
        private long _now;

        public override long TimestampFrequency => 1000;

        public override long GetTimestamp()
        {
            return _now;
        }

        public void Advance(int milliseconds)
        {
            _now += milliseconds;
        }
    }

    private readonly TestTimeProvider _time;
    private readonly VideoPace _pace;

    public VideoPaceTests()
    {
        _time = new TestTimeProvider();
        _pace = new VideoPace(_time);
    }

    private void SendAndReceive(int milliseconds, int times)
    {
        for (var i = 0; i < times; i++)
        {
            _pace.OnSent();
            _time.Advance(milliseconds);
            _pace.OnReceived();
        }
    }

    [Fact]
    public void CanSend_LongButFreeConnection_KeepsSixtyFramesASecond()
    {
        SendAndReceive(100, 1);

        // Six frames are on their way before the first one arrives.
        for (var i = 0; i < 6; i++)
        {
            Assert.True(_pace.CanSend);
            _pace.OnSent();
            _time.Advance(16);
        }

        Assert.True(_pace.CanSend);
    }

    [Fact]
    public void CanSend_NothingArrives_Stops()
    {
        SendAndReceive(20, 1);
        _pace.OnSent();
        Assert.True(_pace.CanSend);

        _time.Advance(200);

        Assert.False(_pace.CanSend);
        _pace.OnReceived();
        Assert.True(_pace.CanSend);
    }

    [Fact]
    public void BitRate_FramesTakeLonger_GoesDownToTheLeast()
    {
        SendAndReceive(20, 1);

        SendAndReceive(300, 60);

        Assert.Equal(VideoPace.MinBitRate, _pace.BitRate);
    }

    [Fact]
    public void BitRate_FreeConnection_GoesUpToTheMost()
    {
        SendAndReceive(20, 3000);

        Assert.Equal(VideoPace.MaxBitRate, _pace.BitRate);
    }

    [Fact]
    public void BitRate_WayBecameLonger_RecoversAfterAWhile()
    {
        SendAndReceive(20, 1);
        SendAndReceive(300, 60);

        SendAndReceive(300, 400);

        Assert.True(_pace.BitRate > VideoPace.MinBitRate * 2);
    }
}
