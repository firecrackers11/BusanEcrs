using System.Collections.Generic;
using System.Runtime.Serialization;
using System.ServiceModel;
using System.Threading;
using SpeedPlayer.Shared.Models;

namespace SpeedPlayer.Shared.Services;

/// <summary>
/// gRPC 서비스 인터페이스 - CancellationToken 버전
/// (DefaultProxyCache 초기화 오류 해결)
/// </summary>
[ServiceContract]
public interface IControllerService
{
    /// <summary>
    /// 양방향 스트리밍: GUI/Panel <-> Host
    /// </summary>
    [OperationContract]
    IAsyncEnumerable<AppStateSnapshot> ControlStream(
        IAsyncEnumerable<ControlCommand> commands,
        CancellationToken cancellationToken = default);
}