namespace SpeedPlayer.Helper;

public static class FileFinder
{
    /// <summary>
    /// 주어진 조건에 맞는 파일 중 Suffix Index가 가장 높은 파일 경로를 반환합니다.
    /// </summary>
    /// <param name="rootPath">파일이 저장된 루트 폴더 경로</param>
    /// <param name="date">경기 날짜</param>
    /// <param name="round">라운드 번호 (예: 1 -> "01")</param>
    /// <param name="camName">카메라 이름 (예: "CAM1")</param>
    /// <returns>파일 전체 경로 (없으면 null)</returns>
    public static string? FindLatestFile(ILogger logger, string rootPath, DateTime date, int round, string camName)
    {
        if (!Directory.Exists(rootPath))
        {
            logger.LogDebug($"Directory not found: {rootPath}");
            return null;
        }

        // 1. 기본 검색 패턴 생성
        // 예: "2023_11_26_01_CAM1"
        string dateStr = date.ToString("yyyy_MM_dd");
        string roundStr = round.ToString("D2"); // 2자리 맞춤 (01, 02...)
        string prefix = $"{dateStr}_{roundStr}_{camName}";

        // 2. 해당 패턴으로 시작하는 mp4 파일들 검색
        // 검색 패턴: "2023_11_26_01_CAM1_*.mp4"
        string searchPattern = $"{prefix}_*.mp4";
        var files = Directory.GetFiles(rootPath, searchPattern);

        if (files.Length == 0)
        {
            logger.LogDebug($"No files found with pattern: {searchPattern} in {rootPath}");
            return null;
        }

        // 3. 파일명에서 suffix_index 파싱 후 최대값 찾기
        var latestFile = files
            .Select(path => new
            {
                Path = path,
                Index = ExtractSuffixIndex(Path.GetFileNameWithoutExtension(path))
            })
            .Where(x => x.Index != -1) // 파싱 실패한 파일 제외
            .OrderByDescending(x => x.Index) // 내림차순 정렬
            .FirstOrDefault();

        return latestFile?.Path;
    }

    // 파일명 뒤쪽에서 숫자만 추출하는 헬퍼 함수
    // 예: "2023_11_26_01_CAM1_05" -> 5 반환
    private static int ExtractSuffixIndex(string fileName)
    {
        // 가장 마지막 '_' 뒤의 문자열을 찾음
        int lastUnderscoreIndex = fileName.LastIndexOf('_');
        if (lastUnderscoreIndex == -1 || lastUnderscoreIndex == fileName.Length - 1)
            return -1;

        string suffixPart = fileName.Substring(lastUnderscoreIndex + 1);

        if (int.TryParse(suffixPart, out int index))
        {
            return index;
        }

        return -1;
    }
}