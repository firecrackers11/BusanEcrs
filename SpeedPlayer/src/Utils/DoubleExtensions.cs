namespace SpeedPlayer.Utils;

public static class DoubleExtensions
{
    // 기본적으로 0.001 정도의 오차를 허용
    public static bool IsApprox(this double value, double target, double tolerance = 0.001)
    {
        return Math.Abs(value - target) < tolerance;
    }
}