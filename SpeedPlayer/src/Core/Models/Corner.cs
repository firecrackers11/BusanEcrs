namespace SpeedPlayer.Core.Models;

/// <summary>
/// 경기 트랙에 8개의 섹션을 지정
/// </summary>
public enum Corner
{
    C1 = 1, // 1Corner
    C2 = 3, // 2Corner
    C3 = 5, // 3Corner
    C4 = 7, // 4Corner
    Center1 = 2, // 1Center
    Center2 = 6, // 2Center
    Home = 0, // Home
    Back = 4 // Back
}