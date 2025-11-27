using System.Collections.Generic;
using System.Runtime.Serialization;
using System.ServiceModel;
using System.Threading;
using SpeedPlayer.Shared.Models;
using ProtoBuf.Grpc;

namespace SpeedPlayer.Shared.Services;

/// <summary>
/// gRPC 서비스 인터페이스 - C# 코드만으로 정의 (Proto 파일 불필요!)
/// </summary>
[ServiceContract]
public interface IControllerService
{
    /// <summary>
    /// 양방향 스트리밍: GUI/Panel <-> Host
    /// </summary>
    IAsyncEnumerable<AppStateSnapshot> ControlStream(
        IAsyncEnumerable<ControlCommand> commands,
        CallContext context = default);
}
