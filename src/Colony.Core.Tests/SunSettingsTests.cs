using Colony;

public class SunSettingsTests
{
    [Fact]
    public void DefaultBuildPreservesSunAndClientDistance()
    {
        Assert.Equal((50f, -30f, 0f), SunSettings.Euler(SunSettings.DefaultAngle));
        Assert.False(SunSettings.OverrideDistance);
        Assert.Equal(.05f, SunSettings.Bias);
        Assert.Equal(.4f, SunSettings.NormalBias);
        Assert.Equal(.2f, SunSettings.NearPlane);
        Assert.Equal(1f, SunSettings.Strength);
    }

    [Fact]
    public void CandidatesChangeOneAxisAtATime()
    {
        Assert.Equal((50f, 0f, 0f), SunSettings.Euler(SunAngle.Axial));
        Assert.Equal((75f, -30f, 0f), SunSettings.Euler(SunAngle.Overhead));
    }

    [Fact]
    public void DistanceTrialKeepsMobileBudgetSmallest()
    {
        Assert.Equal((100f, 150f, 200f, 50f),
            (SunSettings.Low, SunSettings.Medium, SunSettings.High, SunSettings.Mobile));
    }
}
