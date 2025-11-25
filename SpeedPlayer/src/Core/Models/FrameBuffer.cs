using Serilog;

namespace SpeedPlayer.Core.Models;

public class FrameBuffer
{
    public readonly long READABLE = 0;
    public readonly long WRITEABLE = 1;

    private ImageFrame[] frames;
    private int frameCount;
    private int currentRenderIndex;
    private int currentDecodeIndex;

    public FrameBuffer(int size, int dataSize)
    {
        frameCount = size;
        frames = new ImageFrame[frameCount];

        for (int i = 0; i < frameCount; i++)
        {
            frames[i] = new ImageFrame(dataSize);
            frames[i].State = WRITEABLE;
        }

        currentRenderIndex = 0;
        currentDecodeIndex = 0;
    }

    // 렌더러가 다음 처리할 프레임을 가져옴 (수정된 버전)
    public ImageFrame? GetNextFrameForRendering()
    {
        // 모든 프레임이 writeable 상태인지 확인
        bool allWriteable = true;
        for (int i = 0; i < frameCount; i++)
        {
            if (Interlocked.Read(ref frames[i].State) == 0) // readable 상태 확인
            {
                allWriteable = false;
                break;
            }
        }

        // 모든 프레임이 writeable 상태면 처리할 수 있는 프레임이 없음
        if (allWriteable)
        {
            return null;
        }

        // 모든 프레임을 확인하여 readable 상태인 프레임 찾기
        int checkedCount = 0;
        int index = currentRenderIndex;

        while (checkedCount < frameCount)
        {
            // 현재 인덱스의 프레임이 readable 상태인지 확인
            if (Interlocked.Read(ref frames[index].State) == READABLE)
            {
                currentRenderIndex = index; // 현재 인덱스 업데이트
                return frames[index];
            }

            // 다음 인덱스로 이동
            index = (index + 1) % frameCount;
            checkedCount++;
        }

        // 여기까지 오면 모순된 상황이므로 null 반환
        // (allWriteable이 false인데도 readable 프레임을 찾지 못한 경우)
        return null;
    }

    // 렌더러가 프레임 처리를 완료했음을 알림
    public void FinishRendering(ImageFrame frame)
    {
        // 프레임 인덱스 찾기
        int index = Array.IndexOf(frames, frame);
        if (index != -1)
        {
            // 상태를 writeable로 변경
            Interlocked.CompareExchange(ref frames[index].State, WRITEABLE, READABLE);
            // 다음 인덱스로 이동
            currentRenderIndex = (currentRenderIndex + 1) % frameCount;
        }
    }

    // 디코더가 처리할 프레임을 가져옴
    public ImageFrame? GetNextFrameForDecoding()
    {
        // 모든 프레임을 확인하여 writeable 상태인 프레임 찾기
        int checkedCount = 0;
        int index = currentDecodeIndex;

        while (checkedCount < frameCount)
        {
            // 현재 인덱스의 프레임이 writeable 상태인지 확인
            if (Interlocked.Read(ref frames[index].State) == WRITEABLE)
            {
                currentDecodeIndex = index; // 현재 인덱스 업데이트
                return frames[index];
            }

            // 다음 인덱스로 이동
            index = (index + 1) % frameCount;
            checkedCount++;
        }

        // 처리할 수 있는 프레임이 없음
        return null;
    }

    // 디코더가 프레임 처리를 완료했음을 알림
    public void FinishDecoding(ImageFrame frame)
    {
        // 프레임 인덱스 찾기
        int index = Array.IndexOf(frames, frame);
        if (index != -1)
        {
            // 상태를 readable로 변경
            Interlocked.CompareExchange(ref frames[index].State, READABLE, WRITEABLE);
            // 다음 인덱스로 이동
            currentDecodeIndex = (currentDecodeIndex + 1) % frameCount;
        }
    }

    public bool IsAllFramesRendered()
    {
        for (int i = 0; i < frameCount; i++)
        {
            if (Interlocked.Read(ref frames[i].State) == READABLE) // writeable 상태 확인
            {
                return false;
            }
        }
        return true;
    }

    // 버퍼 상태 출력 (디버깅용)
    public void PrintBufferState()
    {
        Log.Debug("Buffer State:");
        for (int i = 0; i < frameCount; i++)
        {
            Log.Debug($"Frame {i}: {(Interlocked.Read(ref frames[i].State) == 0 ? "Readable" : "Writeable")}");
        }
    }
}