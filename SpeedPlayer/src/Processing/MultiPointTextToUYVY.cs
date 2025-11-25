using Serilog;
using SkiaSharp;
using System;
using System.Collections.Generic;

namespace SpeedPlayer.App.TestPrograms.Processing;

public class MultiPointTextToUYVY
{
    private int _width;
    private int _height;
    private byte[] _uyvyBuffer;
    private readonly List<TextInfo> _textInfos;
    private readonly SKFont _font;
    private readonly SKPaint _textPaint;
    private readonly SKPaint _outlineTextPaint;

    /// <summary>
    /// 텍스트 정보를 담는 내부 클래스
    /// </summary>
    private class TextInfo
    {
        public string CurrentText { get; set; }
        public byte[] RgbaData { get; set; }
        public SKImageInfo ImageInfo { get; set; }
        public int TextWidth { get; set; }
        public int TextHeight { get; set; }
        public int PositionX { get; set; }
        public int PositionY { get; set; }
        public bool NeedsUpdate { get; set; } = true;
        public bool IsVisible { get; set; } = true;
        public SKColor TextColor { get; set; }
        public SKColor OutlineColor { get; set; }
    }

    /// <summary>
    /// MultiPointTextToUYVY 생성자
    /// </summary>
    /// <param name="width">출력 화면 너비</param>
    /// <param name="height">출력 화면 높이</param>
    /// <param name="textSize">텍스트 크기</param>
    public MultiPointTextToUYVY(int width = 1920, int height = 1080, float textSize = 70)
    {
        _width = width;
        _height = height;
        _uyvyBuffer = new byte[width * height * 2];
        _textInfos = new List<TextInfo>();

        _font = new SKFont(SKTypeface.FromFamilyName("Lucida Console"), textSize, 1, 0);
        _font.ScaleX = 0.8f;

        _textPaint = new SKPaint
        {
            Color = new SKColor(255, 255, 255, 255), // 기본 흰색
            IsAntialias = true,
        };

        _outlineTextPaint = new SKPaint
        {
            Color = new SKColor(0, 0, 0, 255), // 기본 검정색 테두리
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 5
        };
    }

    /// <summary>
    /// 새 텍스트 항목을 추가합니다
    /// </summary>
    /// <param name="text">표시할 텍스트</param>
    /// <param name="x">X 좌표</param>
    /// <param name="y">Y 좌표</param>
    /// <param name="textColor">텍스트 색상 (기본값: 흰색)</param>
    /// <param name="outlineColor">외곽선 색상 (기본값: 검정색)</param>
    /// <returns>추가된 텍스트의 인덱스</returns>
    public int AddText(string text, int x, int y, SKColor? textColor = null, SKColor? outlineColor = null)
    {
        var textInfo = new TextInfo
        {
            CurrentText = text,
            PositionX = x,
            PositionY = y,
            TextColor = textColor ?? new SKColor(255, 255, 255, 255),
            OutlineColor = outlineColor ?? new SKColor(0, 0, 0, 255),
            IsVisible = true
        };

        InitializeTextBitmap(textInfo);
        _textInfos.Add(textInfo);

        return _textInfos.Count - 1; // 추가된 텍스트의 인덱스 반환
    }

    /// <summary>
    /// 텍스트 비트맵을 초기화합니다
    /// </summary>
    private unsafe void InitializeTextBitmap(TextInfo textInfo)
    {
        // 텍스트 경계 계산
        var bounds = new SKRect();

        // 임시 페인트 생성 (텍스트 색상 및 외곽선 색상 반영)
        using var tempOutlinePaint = new SKPaint
        {
            Color = textInfo.OutlineColor,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = _outlineTextPaint.StrokeWidth
        };

        _font.MeasureText(textInfo.CurrentText, out bounds, tempOutlinePaint);

        textInfo.TextWidth = (int)Math.Ceiling(bounds.Width) + 50; // 여유 공간 추가
        textInfo.TextHeight = (int)Math.Ceiling(bounds.Height) + 20;

        if (textInfo.TextWidth <= 0) textInfo.TextWidth = 1;
        if (textInfo.TextHeight <= 0) textInfo.TextHeight = 1;

        // 이미지 버퍼 생성
        textInfo.ImageInfo = new SKImageInfo(textInfo.TextWidth, textInfo.TextHeight, SKColorType.Rgba8888, SKAlphaType.Premul);
        textInfo.RgbaData = new byte[textInfo.ImageInfo.BytesSize];

        UpdateTextBitmap(textInfo);
    }

    /// <summary>
    /// 텍스트 비트맵을 업데이트합니다
    /// </summary>
    private unsafe void UpdateTextBitmap(TextInfo textInfo)
    {
        // 임시 페인트 생성 (텍스트 색상 및 외곽선 색상 반영)
        using var tempTextPaint = new SKPaint
        {
            Color = textInfo.TextColor,
            IsAntialias = true
        };

        using var tempOutlinePaint = new SKPaint
        {
            Color = textInfo.OutlineColor,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = _outlineTextPaint.StrokeWidth
        };

        fixed (byte* rgbaPtr = textInfo.RgbaData)
        {
            using (var surface = SKSurface.Create(textInfo.ImageInfo, (IntPtr)rgbaPtr, textInfo.ImageInfo.RowBytes))
            {
                if (surface == null)
                {
                    Log.Error("FATAL: SKSurface.Create failed");
                    return;
                }

                var canvas = surface.Canvas;
                canvas.Clear(SKColors.Transparent);

                // 텍스트 경계 계산
                var bounds = new SKRect();
                _font.MeasureText(textInfo.CurrentText, out bounds, tempOutlinePaint);

                // 텍스트 그리기 (외곽선 먼저, 그 다음 텍스트)
                canvas.DrawText(textInfo.CurrentText, 0, -bounds.Top, _font, tempOutlinePaint);
                canvas.DrawText(textInfo.CurrentText, 0, -bounds.Top, _font, tempTextPaint);

                canvas.Flush();
            }
        }

        textInfo.NeedsUpdate = false;
    }

    /// <summary>
    /// UYVY 버퍼를 가져옵니다
    /// </summary>
    public byte[] GetUYVYBuffer()
    {
        return _uyvyBuffer;
    }

    /// <summary>
    /// 지정된 인덱스의 텍스트를 업데이트합니다
    /// </summary>
    public void UpdateText(int index, string newText)
    {
        if (index < 0 || index >= _textInfos.Count)
            throw new ArgumentOutOfRangeException(nameof(index));

        var textInfo = _textInfos[index];
        if (textInfo.CurrentText != newText)
        {
            textInfo.CurrentText = newText;
            textInfo.NeedsUpdate = true;
            textInfo.IsVisible = !string.IsNullOrEmpty(newText);

            // 텍스트가 변경되면 비트맵 크기를 다시 계산해야 할 수 있음
            InitializeTextBitmap(textInfo);
        }
    }

    /// <summary>
    /// 모든 텍스트를 업데이트합니다
    /// </summary>
    public void UpdateAllTexts(string[] newTexts)
    {
        if (newTexts.Length != _textInfos.Count)
            throw new ArgumentException("Number of texts must match the number of items");

        for (int i = 0; i < newTexts.Length; i++)
        {
            UpdateText(i, newTexts[i]);
        }
    }

    /// <summary>
    /// 텍스트의 위치를 변경합니다
    /// </summary>
    public void SetTextPosition(int index, int x, int y)
    {
        if (index < 0 || index >= _textInfos.Count)
            throw new ArgumentOutOfRangeException(nameof(index));

        var textInfo = _textInfos[index];
        textInfo.PositionX = x;
        textInfo.PositionY = y;
    }

    /// <summary>
    /// 텍스트의 색상을 변경합니다
    /// </summary>
    public void SetTextColor(int index, SKColor textColor, SKColor? outlineColor = null)
    {
        if (index < 0 || index >= _textInfos.Count)
            throw new ArgumentOutOfRangeException(nameof(index));

        var textInfo = _textInfos[index];
        textInfo.TextColor = textColor;
        if (outlineColor.HasValue)
        {
            textInfo.OutlineColor = outlineColor.Value;
        }
        textInfo.NeedsUpdate = true;
        UpdateTextBitmap(textInfo);
    }

    /// <summary>
    /// 텍스트의 가시성을 설정합니다
    /// </summary>
    public void SetTextVisibility(int index, bool isVisible)
    {
        if (index < 0 || index >= _textInfos.Count)
            throw new ArgumentOutOfRangeException(nameof(index));

        //_textInfos[index].IsVisible = isVisible;
    }

    /// <summary>
    /// 모든 텍스트의 가시성을 설정합니다
    /// </summary>
    public void SetAllTextVisibility(bool isVisible)
    {
        foreach (var textInfo in _textInfos)
        {
            textInfo.IsVisible = isVisible;
        }
    }

    /// <summary>
    /// 원본 UYVY 버퍼에 모든 텍스트를 적용합니다
    /// </summary>
    public void ApplyTextToUYVY(byte[] originalUYVY)
    {
        // 원본 버퍼 복사
        //Buffer.BlockCopy(originalUYVY, 0, _uyvyBuffer, 0, Math.Min(originalUYVY.Length, _uyvyBuffer.Length));
        _uyvyBuffer = originalUYVY;

        // 각 텍스트에 대해 처리
        foreach (var textInfo in _textInfos)
        {
            // 보이지 않는 텍스트는 처리하지 않음
            if (!textInfo.IsVisible)
                continue;

            // 필요한 경우 비트맵 업데이트
            if (textInfo.NeedsUpdate)
            {
                UpdateTextBitmap(textInfo);
            }

            // UYVY 버퍼에 텍스트 적용
            ApplyTextInfoToUYVY(textInfo);
        }
    }

    /// <summary>
    /// 특정 텍스트 정보를 UYVY 버퍼에 적용합니다
    /// </summary>
    private unsafe void ApplyTextInfoToUYVY(TextInfo textInfo)
    {
        int x = textInfo.PositionX;
        int y = textInfo.PositionY;

        // 경계 확인
        if (x < 0) x = 0;
        if (y < 0) y = 0;
        if (x + textInfo.TextWidth > _width) x = _width - textInfo.TextWidth;
        if (y + textInfo.TextHeight > _height) y = _height - textInfo.TextHeight;

        fixed (byte* rgbaPtr = textInfo.RgbaData)
        {
            for (int ty = 0; ty < textInfo.TextHeight; ty++)
            {
                for (int tx = 0; tx < textInfo.TextWidth; tx++)
                {
                    int srcOffset = (ty * textInfo.TextWidth + tx) * 4;
                    byte red = rgbaPtr[srcOffset];
                    byte green = rgbaPtr[srcOffset + 1];
                    byte blue = rgbaPtr[srcOffset + 2];
                    byte alpha = rgbaPtr[srcOffset + 3];

                    if (alpha == 0)
                        continue;

                    ApplyPixelToUYVY(x + tx, y + ty, red, green, blue);
                }
            }
        }
    }

    /// <summary>
    /// 단일 픽셀을 UYVY 버퍼에 적용합니다
    /// </summary>
    private void ApplyPixelToUYVY(int x, int y, byte red, byte green, byte blue)
    {
        // 화면 경계 확인
        if (x < 0 || x >= _width || y < 0 || y >= _height)
            return;

        // RGB를 YUV로 변환
        byte Y = (byte)(0.299 * red + 0.587 * green + 0.114 * blue);
        byte U = (byte)(-0.169 * red - 0.331 * green + 0.5 * blue + 128);
        byte V = (byte)(0.5 * red - 0.419 * green - 0.081 * blue + 128);

        // UYVY 포맷에서 픽셀 위치 계산
        // UYVY는 4바이트로 2픽셀을 인코딩 (U, Y1, V, Y2)
        int pixelPairIndex = y * _width + (x & ~1); // 짝수 인덱스로 내림
        int bufferIndex = pixelPairIndex * 2;

        // 버퍼 범위 검사
        if (bufferIndex + 3 >= _uyvyBuffer.Length)
            return;

        if ((x % 2) == 0) // 짝수 픽셀
        {
            _uyvyBuffer[bufferIndex] = U;     // U
            _uyvyBuffer[bufferIndex + 1] = Y; // Y1
                                              // V와 Y2는 변경하지 않음 (다음 픽셀이 텍스트가 아니면 원본 유지)
        }
        else // 홀수 픽셀
        {
            _uyvyBuffer[bufferIndex + 2] = V;     // V
            _uyvyBuffer[bufferIndex + 3] = Y;     // Y2
                                                  // U와 Y1은 변경하지 않음 (이전 픽셀이 텍스트가 아니면 원본 유지)
        }
    }

    /// <summary>
    /// 지정된 인덱스의 텍스트를 제거합니다
    /// </summary>
    public void RemoveText(int index)
    {
        if (index < 0 || index >= _textInfos.Count)
            throw new ArgumentOutOfRangeException(nameof(index));

        _textInfos.RemoveAt(index);
    }

    /// <summary>
    /// 모든 텍스트를 제거합니다
    /// </summary>
    public void ClearAllTexts()
    {
        _textInfos.Clear();
    }
}