using System.Text.RegularExpressions;

namespace SpeedPlayer.Helper;

public static class FileFinder
{
    // 정규식 컴파일: "_I" 뒤에 오는 숫자만 정확하게 추출 (예: _I05 -> 5)
    private static readonly Regex IndexRegex = new Regex(@"_I(\d+)", RegexOptions.Compiled);

    /// <summary>
    /// 주어진 조건에 맞는 파일 중 Index(I값)가 가장 높은 파일 경로를 반환합니다.
    /// 호출 시 ext 파라미터로 확장자를 지정합니다. (기본값: .mp4)
    /// </summary>
    public static string? FindLatestFile(ILogger logger, string rootPath, DateTime date, int round, string camName, string ext = ".mp4")
    {
        if (!Directory.Exists(rootPath))
        {
            logger.LogInformation($"Directory not found: {rootPath}");
            return null;
        }

        string dateStr = date.ToString("yyyy_MM_dd");
        string roundStr = $"R{round:D2}"; 
        
        // 검색 패턴 생성
        // 예: CAM1_2025_12_02_R01_I*.mp4 (또는 .txt)
        string prefix = $"{camName}_{dateStr}_{roundStr}"; 
        string searchPattern = $"{prefix}_I*{ext}";

        logger.LogInformation($"Searching for {searchPattern}");
        
        // 지정된 확장자(ext)를 가진 파일만 검색
        var files = Directory.GetFiles(rootPath, searchPattern);

        if (files.Length == 0)
        {
            logger.LogInformation($"No files found with pattern: {searchPattern} in {rootPath}");
            return null;
        }

        // 파일명에서 인덱스(I값) 파싱하여 최대값 찾기
        var latestFile = files
            .Select(path => new
            {
                Path = path,
                // Regex를 사용해 숫자만 안전하게 추출
                Index = ExtractIndexFromTag(Path.GetFileNameWithoutExtension(path))
            })
            .Where(x => x.Index != -1) // 파싱 실패한 파일 제외
            .OrderByDescending(x => x.Index) // 가장 높은 번호 우선
            .FirstOrDefault();

        return latestFile?.Path;
    }

    private static int ExtractIndexFromTag(string fileName)
    {
        // 정규식을 사용하여 _I 뒤의 숫자를 찾습니다.
        // 파일명이 "..._I05" 든 "..._I05_Backup" 이든 숫자 05를 정확히 찾아냅니다.
        var match = IndexRegex.Match(fileName);
        
        if (match.Success && int.TryParse(match.Groups[1].Value, out int index))
        {
            return index;
        }

        return -1;
    }
}