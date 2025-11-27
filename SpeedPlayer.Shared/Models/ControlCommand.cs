using System;
using System.Runtime.Serialization;

namespace SpeedPlayer.Shared.Models;

/// <summary>
/// 컨트롤 명령 (GUI/Panel -> Host)
/// </summary>
[DataContract]
public record struct ControlCommand
{
    [DataMember(Order = 1)]
    public ControlCommandId CommandId { get; init; }

    [DataMember(Order = 2)]
    public int IntValue { get; init; }

    [DataMember(Order = 3)]
    public double DoubleValue { get; init; }

    [DataMember(Order = 4)]
    public string SenderId { get; init; } = "";

    [DataMember(Order = 5)]
    public long Timestamp { get; init; }

    public ControlCommand() { }

    public ControlCommand(
        ControlCommandId commandId,
        int intValue = 0,
        double doubleValue = 0,
        string senderId = "")
    {
        CommandId = commandId;
        IntValue = intValue;
        DoubleValue = doubleValue;
        SenderId = senderId;
        Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    }
}
