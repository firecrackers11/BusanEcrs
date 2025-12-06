using System;
using System.Runtime.Serialization;
using ProtoBuf;

namespace SpeedPlayer.Shared.Models;

/// <summary>
/// 컨트롤 명령 (GUI/Panel -> Host)
/// </summary>
[DataContract]
[ProtoContract]
public record class ControlCommand
{
    [DataMember(Order = 1)]
    [ProtoMember(1)]
    public ControlCommandId CommandId { get; init; }

    [DataMember(Order = 2)]
    [ProtoMember(2)]
    public int IntValue { get; init; }

    [DataMember(Order = 3)]
    [ProtoMember(3)]
    public double DoubleValue { get; init; }

    [DataMember(Order = 4)]
    [ProtoMember(4)]
    public string SenderId { get; init; } = "";

    [DataMember(Order = 5)]
    [ProtoMember(5)]
    public long Timestamp { get; init; }

    [DataMember(Order = 6)]
    [ProtoMember(6)]
    public string TextData { get; init; } = "";

    public ControlCommand() { }

    public ControlCommand(
        ControlCommandId commandId,
        int intValue = 0,
        double doubleValue = 0,
        string senderId = "",
        string textData = "") // 생성자 파라미터 추가
    {
        CommandId = commandId;
        IntValue = intValue;
        DoubleValue = doubleValue;
        SenderId = senderId;
        TextData = textData;
        Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    }
}
