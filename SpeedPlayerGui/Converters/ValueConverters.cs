using Avalonia.Data.Converters;
using Avalonia.Media;
using System;
using System.Globalization;

namespace SpeedPlayerGui.Converters;

/// <summary>
/// 정수값이 파라미터와 일치하는지 확인
/// </summary>
public class IntMatchConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is int intValue && parameter is string paramStr && int.TryParse(paramStr, out int paramValue))
        {
            return intValue == paramValue;
        }
        return false;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is bool boolValue && boolValue && parameter is string paramStr && int.TryParse(paramStr, out int paramValue))
        {
            return paramValue;
        }
        return 0;
    }
}

/// <summary>
/// 녹화 상태에 따라 색상 반환
/// </summary>
public class RecordingColorConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is bool isRecording)
        {
            return isRecording ? Colors.Red : Colors.White;
        }
        return Colors.White;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// 연결 상태에 따라 색상 반환
/// </summary>
public class ConnectionColorConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is bool isConnected)
        {
            return isConnected ? Brushes.Lime : Brushes.OrangeRed;
        }
        return Brushes.Gray;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
