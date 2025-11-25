using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Serilog;
using SkiaSharp;

namespace SpeedPlayer.App.TestPrograms.Processing;

public class MultiLineTextToUYVY
{
    private int _width;
    private int _height;
    private byte[] _uyvyBuffer;
    private List<LineInfo> _lineInfos;
    private readonly SKFont _font;
    private readonly SKPaint _textPaint;
    private readonly SKPaint _outlineTextPaint;
    private readonly float _lineHeight;
    private readonly int _maxLines;
    private readonly int _startX;
    private readonly int _startY;
    private readonly bool _bottomToTop;

    private class LineInfo
    {
        public string Template { get; set; }
        public string CurrentText { get; set; }
        public byte[] RgbaData { get; set; }
        public SKImageInfo ImageInfo { get; set; }
        public int TextWidth { get; set; }
        public int TextHeight { get; set; }
        public int PositionX { get; set; }
        public int PositionY { get; set; }
        public bool NeedsUpdate { get; set; } = true;
        public bool IsVisible { get; set; } = true;
    }

    public MultiLineTextToUYVY(
        string[] templateLines,
        int width = 1920,
        int height = 1080,
        float textSize = 40,
        int startX = 0,
        int startY = 0,
        bool allLinesVisibleInitially = true,
        bool bottomToTop = false)
    {
        _width = width;
        _height = height;
        _startX = startX;
        _startY = startY;
        _maxLines = templateLines.Length;
        _bottomToTop = bottomToTop;

        _uyvyBuffer = new byte[width * height * 2];

        _font = new SKFont(SKTypeface.Default, textSize, 1, 0);

        _textPaint = new SKPaint
        {
            Color = new SKColor(255, 255, 255, 255),
            IsAntialias = true,
        };

        _outlineTextPaint = new SKPaint
        {
            Color = new SKColor(0, 0, 0, 255),
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 5
        };

        // 라인 높이 계산
        var bounds = new SKRect();
        _font.MeasureText("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789", out bounds, _outlineTextPaint);
        _lineHeight = bounds.Height * 1.2f; // 줄 간격을 위해 20% 추가

        // 모든 라인에 대한 정보 초기화
        _lineInfos = new List<LineInfo>();
        for (int i = 0; i < templateLines.Length; i++)
        {
            var position = CalculateLinePosition(i, templateLines.Length);

            var lineInfo = new LineInfo
            {
                Template = templateLines[i],
                CurrentText = templateLines[i],
                PositionX = position.X,
                PositionY = position.Y,
                IsVisible = allLinesVisibleInitially
            };

            // 템플릿 텍스트에 맞는 비트맵 생성
            InitializeLineBitmap(lineInfo);
            _lineInfos.Add(lineInfo);
        }
    }

    private unsafe void InitializeLineBitmap(LineInfo lineInfo)
    {
        // 텍스트 경계 계산
        var bounds = new SKRect();
        _font.MeasureText(lineInfo.Template, out bounds, _outlineTextPaint);

        lineInfo.TextWidth = (int)Math.Ceiling(bounds.Width) + 50;
        lineInfo.TextHeight = (int)Math.Ceiling(bounds.Height) + 20;

        if (lineInfo.TextWidth <= 0) lineInfo.TextWidth = 1;
        if (lineInfo.TextHeight <= 0) lineInfo.TextHeight = 1;

        // 작은 버퍼로 새로 만들기
        lineInfo.ImageInfo = new SKImageInfo(lineInfo.TextWidth, lineInfo.TextHeight, SKColorType.Rgba8888, SKAlphaType.Premul);
        lineInfo.RgbaData = new byte[lineInfo.ImageInfo.BytesSize];

        UpdateLineBitmap(lineInfo);
    }

    private unsafe void UpdateLineBitmap(LineInfo lineInfo)
    {
        fixed (byte* rgbaPtr = lineInfo.RgbaData)
        {
            using (var surface = SKSurface.Create(lineInfo.ImageInfo, (IntPtr)rgbaPtr, lineInfo.ImageInfo.RowBytes))
            {
                if (surface == null)
                {
                    Log.Error("FATAL: SKSurface.Create failed");
                    return;
                }

                var canvas = surface.Canvas;
                canvas.Clear(SKColors.Transparent);

                // 좌표 (0, 0) 기준으로 그리기
                var bounds = new SKRect();
                _font.MeasureText(lineInfo.CurrentText, out bounds, _outlineTextPaint);

                canvas.DrawText(lineInfo.CurrentText, 0, -bounds.Top, _font, _outlineTextPaint);
                canvas.DrawText(lineInfo.CurrentText, 0, -bounds.Top, _font, _textPaint);

                canvas.Flush();
            }
        }

        //lineInfo.NeedsUpdate = false;
    }

    public byte[] GetUYVYBuffer()
    {
        return _uyvyBuffer;
    }

    // 특정 라인의 텍스트를 업데이트
    public void UpdateText(int lineIndex, string newText)
    {
        if (lineIndex < 0 || lineIndex >= _lineInfos.Count)
            throw new ArgumentOutOfRangeException(nameof(lineIndex));

        var lineInfo = _lineInfos[lineIndex];
        if (lineInfo.CurrentText != newText)
        {
            lineInfo.CurrentText = newText;
            lineInfo.NeedsUpdate = true;
            lineInfo.IsVisible = !string.IsNullOrEmpty(newText);
        }
    }

    // 모든 라인의 텍스트를 한번에 업데이트
    public void UpdateAllTexts(string[] newTexts)
    {
        if (newTexts.Length != _lineInfos.Count)
            throw new ArgumentException("Number of texts must match the number of lines");

        for (int i = 0; i < newTexts.Length; i++)
        {
            UpdateText(i, newTexts[i]);
        }
    }

    // 원본 UYVY 버퍼에 모든 텍스트 적용
    public void ApplyTextToUYVY(byte[] originalUYVY)
    {
        // 원본 버퍼 복사
        _uyvyBuffer = originalUYVY;

        // 각 라인에 대해 처리
        foreach (var lineInfo in _lineInfos)
        {
            // 보이지 않는 라인은 처리하지 않음
            if (!lineInfo.IsVisible)
                continue;

            // 필요한 경우 비트맵 업데이트
            if (lineInfo.NeedsUpdate)
            {
                UpdateLineBitmap(lineInfo);
            }

            // UYVY 버퍼에 텍스트 적용
            ApplyLineToUYVY(lineInfo);
        }
    }

    private unsafe void ApplyLineToUYVY(LineInfo lineInfo)
    {
        int x = lineInfo.PositionX;
        int y = lineInfo.PositionY;

        // 경계 확인
        if (x < 0) x = 0;
        if (y < 0) y = 0;
        if (x + lineInfo.TextWidth > _width) x = _width - lineInfo.TextWidth;
        if (y + lineInfo.TextHeight > _height) y = _height - lineInfo.TextHeight;

        fixed (byte* rgbaPtr = lineInfo.RgbaData)
        {
            for (int ty = 0; ty < lineInfo.TextHeight; ty++)
            {
                for (int tx = 0; tx < lineInfo.TextWidth; tx++)
                {
                    int srcOffset = (ty * lineInfo.TextWidth + tx) * 4;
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

    private void ApplyPixelToUYVY(int x, int y, byte red, byte green, byte blue)
    {
        // RGB를 YUV로 변환
        byte Y = (byte)(0.299 * red + 0.587 * green + 0.114 * blue);
        byte U = (byte)(-0.169 * red - 0.331 * green + 0.5 * blue + 128);
        byte V = (byte)(0.5 * red - 0.419 * green - 0.081 * blue + 128);

        // UYVY 포맷에서 픽셀 위치 계산
        // UYVY는 4바이트로 2픽셀을 인코딩 (U, Y1, V, Y2)
        int pixelPairIndex = y * _width + (x & ~1); // 짝수 인덱스로 내림
        int bufferIndex = pixelPairIndex * 2;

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

    // 텍스트 위치 설정
    public void SetLinePosition(int lineIndex, int x, int y)
    {
        if (lineIndex < 0 || lineIndex >= _lineInfos.Count)
            throw new ArgumentOutOfRangeException(nameof(lineIndex));

        var lineInfo = _lineInfos[lineIndex];
        lineInfo.PositionX = x;
        lineInfo.PositionY = y;
    }

    // 모든 라인의 위치를 시작점으로부터 계산하여 설정
    public void ResetLinePositions()
    {
        for (int i = 0; i < _lineInfos.Count; i++)
        {
            var position = CalculateLinePosition(i, _lineInfos.Count);
            _lineInfos[i].PositionX = position.X;
            _lineInfos[i].PositionY = position.Y;
        }
    }

    // 라인 위치 계산 (아래에서 위로 또는 위에서 아래로)
    private (int X, int Y) CalculateLinePosition(int lineIndex, int totalLines)
    {
        int x = _startX;
        int y;

        if (_bottomToTop)
        {
            // 아래에서 위로: 인덱스 0이 가장 아래에 위치
            // totalLines - 1 - lineIndex를 사용하여 순서를 뒤집음
            y = _startY - (int)((totalLines - 1 - lineIndex) * _lineHeight);
        }
        else
        {
            // 위에서 아래로: 인덱스 0이 가장 위에 위치
            y = _startY + (int)(lineIndex * _lineHeight);
        }

        return (x, y);
    }

    // 라인의 가시성 설정
    public void SetLineVisibility(int lineIndex, bool isVisible)
    {
        if (lineIndex < 0 || lineIndex >= _lineInfos.Count)
            throw new ArgumentOutOfRangeException(nameof(lineIndex));

        _lineInfos[lineIndex].IsVisible = isVisible;
    }

    // 모든 라인의 가시성 설정
    public void SetAllLinesVisibility(bool isVisible)
    {
        foreach (var lineInfo in _lineInfos)
        {
            lineInfo.IsVisible = isVisible;
        }
    }

    // 첫 N개 라인만 표시하고 나머지는 숨김
    public void ShowFirstNLines(int count)
    {
        if (count < 0 || count > _lineInfos.Count)
            throw new ArgumentOutOfRangeException(nameof(count));

        for (int i = 0; i < _lineInfos.Count; i++)
        {
            _lineInfos[i].IsVisible = (i < count);
        }
    }

    // 가시적인 라인 수 반환
    public int GetVisibleLineCount()
    {
        return _lineInfos.Count(line => line.IsVisible);
    }
}