using SpeedPlayer.Core.Models;

namespace SpeedPlayer.Core.Interfaces;

public interface IFrameProcessor
{
    /// <summary>
    /// mark in/out, 타임코드 등 오버레이 추가
    /// </summary>
    Task<VideoFrame> ProcessFrameAsync(VideoFrame inputFrame, FrameMetadata metadata, CancellationToken cancellationToken = default);
}