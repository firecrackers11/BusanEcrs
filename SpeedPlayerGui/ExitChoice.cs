namespace SpeedPlayerGui;

public enum ExitChoice
{
    PlayerExit,      // 재생기 종료(재시작 목적)
    SystemShutdown,  // 전체 시스템 종료(모든 인코더에 종료 전달)
    Cancel
}