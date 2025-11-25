namespace SpeedPlayer.Core.Models;

public class ImageFrame
{
    public const long READABLE = 0;
    public const long WRITEABLE = 1;

    public long State; // 0:readable, 1:writeable
    public byte[] Data;

    public ImageFrame(int size)
    {
        State = 0;
        Data = new byte[size];
    }
}