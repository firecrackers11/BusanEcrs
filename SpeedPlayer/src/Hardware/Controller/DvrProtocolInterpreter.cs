using SpeedPlayer.Core.Models;
using SpeedPlayer.Shared.Models;

namespace SpeedPlayer.Hardware.Controller;

// 기존 DvrInputList의 상수값들을 그대로 가져왔습니다 (참조 편의상 내부에 정의하거나 별도 파일로 관리)
public static class InputConsts
{
    public const int ROUND_START = 0;  // 00 ~ 19
    public const int LAP_START = 20;   // 20 ~ 25

    public const int CORNER_START = 36;
    public const int CORNER_HOME = 43;

    public const int CAM_START = 44;
    public const int CAM_ALL = 50;
    public const int CAM_FIX = 51;

    public const int REWIND = 52;
    public const int PLAY = 53;
    public const int FASTWIND = 54;
    public const int STOP = 55;
    public const int PAUSE = 56;

    public const int SLOW_BACKWARD = 57;
    public const int SLOW_FORWARD = 58;
    public const int MID_BACKWARD = 59;
    public const int MID_FORWARD = 60;

    public const int RECORD_STOP = 69;
    public const int RECORD_START = 70;

    public const int JOG_BACK = 101;
    public const int JOG_FWD = 102;

    public const int MARK_IN = 27;
    public const int MARK_CLEAR = 28;
    public const int MARK_OUT = 29;

    public const int PLAYER_START = 61; // ~ 67
    public const int CALL_CHECK = 68;
}

public class DvrProtocolInterpreter
{
    // 바이트(io)를 받아서 명령(ControlCommand)으로 변환
    // 반환값이 null이면 매핑되지 않은 입력
    public static ControlCommand? Translate(byte io)
    {
        ControlCommand? cmd = null;

        // 1. Range Based Logic (값 계산이 필요한 버튼들)

        // --- Round (1~20) ---
        if (io >= InputConsts.ROUND_START && io < InputConsts.ROUND_START + 20)
        {
            var roundNum = io - InputConsts.ROUND_START + 1; // 1-based index
            cmd = new ControlCommand(ControlCommandId.SelectRound, intValue: roundNum);
        }
        // --- Lap (1~6) ---
        else if (io >= InputConsts.LAP_START && io < InputConsts.LAP_START + 6)
        {
            var lapNum = io - InputConsts.LAP_START + 1;
            cmd = new ControlCommand(ControlCommandId.SelectLap, intValue: lapNum);
        }
        // --- Corner ---
        else if (io >= InputConsts.CORNER_START && io <= InputConsts.CORNER_HOME)
        {
            // 기존 로직 유지: Home은 0, 나머지는 1부터 시작
            int cornerVal = (io == InputConsts.CORNER_HOME) ? 0 : (io - InputConsts.CORNER_START + 1);
            cmd = new ControlCommand(ControlCommandId.SelectCorner, intValue: cornerVal);
        }
        // --- Camera ---
        else if (io >= InputConsts.CAM_START && io <= InputConsts.CAM_FIX)
        {
            if (io == InputConsts.CAM_ALL)
                cmd = new ControlCommand(ControlCommandId.AllCamera);
            else if (io == InputConsts.CAM_FIX)
                cmd = new ControlCommand(ControlCommandId.CameraFix);
            else
                cmd = new ControlCommand(ControlCommandId.SelectCamera, intValue: io - InputConsts.CAM_START + 1);
        }
        // --- Player Select ---
        else if (io >= InputConsts.PLAYER_START && io < InputConsts.PLAYER_START + 7)
        {
            cmd = new ControlCommand(ControlCommandId.SelectPlayer, intValue: io - InputConsts.PLAYER_START + 1);
        }

        // 2. Direct Logic (단순 기능 버튼들)
        else
        {
            switch (io)
            {
                case InputConsts.PLAY:          cmd = new ControlCommand(ControlCommandId.Play); break;
                case InputConsts.STOP:          cmd = new ControlCommand(ControlCommandId.Stop); break;
                case InputConsts.PAUSE:         cmd = new ControlCommand(ControlCommandId.Pause); break;
                case InputConsts.FASTWIND:      cmd = new ControlCommand(ControlCommandId.FastForward); break;
                case InputConsts.REWIND:        cmd = new ControlCommand(ControlCommandId.Rewind); break;

                case InputConsts.RECORD_START:  cmd = new ControlCommand(ControlCommandId.Record); break;
                case InputConsts.RECORD_STOP:   cmd = new ControlCommand(ControlCommandId.RecordStop); break;

                case InputConsts.SLOW_FORWARD:  cmd = new ControlCommand(ControlCommandId.StepForward); break;
                case InputConsts.SLOW_BACKWARD: cmd = new ControlCommand(ControlCommandId.StepBackward); break;
                case InputConsts.MID_FORWARD:   cmd = new ControlCommand(ControlCommandId.MiddleForward); break;
                case InputConsts.MID_BACKWARD:  cmd = new ControlCommand(ControlCommandId.MiddleBackward); break;

                case InputConsts.MARK_IN:       cmd = new ControlCommand(ControlCommandId.MarkIn); break;
                case InputConsts.MARK_OUT:      cmd = new ControlCommand(ControlCommandId.MarkOut); break;
                case InputConsts.MARK_CLEAR:    cmd = new ControlCommand(ControlCommandId.MarkClear); break;

                case InputConsts.CALL_CHECK:    cmd = new ControlCommand(ControlCommandId.CallPlayerCheck); break;

                // Jog는 Delta 값을 IntValue에 넣어서 처리
                case InputConsts.JOG_FWD:       cmd = new ControlCommand(ControlCommandId.Jog, intValue: 1); break;
                case InputConsts.JOG_BACK:      cmd = new ControlCommand(ControlCommandId.Jog, intValue: -1); break;
            }
        }

        return cmd;
    }
}