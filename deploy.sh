#!/bin/bash

# --- 설정 변수 ---
# 외부 PC의 IP 주소
TARGET_HOST="192.168.0.121"
# 외부 PC에 접속할 사용자 이름 (배포할 디렉토리에 쓸 권한이 있어야 합니다)
TARGET_USER="speed" # <-- **여기를 외부 PC의 사용자 이름으로 변경하세요**
# 외부 PC에 배포될 상위 디렉토리
TARGET_DIR="/home/${TARGET_USER}/SpeedPlayer_Deployment" # <-- **여기를 원하는 경로로 변경 가능**

# 배포할 로컬 디렉토리 (현재 작업 디렉토리 기준)
# SpeedPlayer 프로젝트의 Debug 빌드 경로
SOURCE_SPEEDPLAYER="./SpeedPlayer/bin/Release/net10.0/"
# SpeedPlayerGui 프로젝트의 Debug 빌드 경로
SOURCE_SPEEDPLAYERGUI="./SpeedPlayerGui/bin/Release/net10.0/"

# --- 함수 정의 ---
# 배포 실행 함수
deploy_project() {
    local project_name=$1
    local source_path=$2
    local target_path="${TARGET_DIR}/${project_name}/"
    
    echo "============================================="
    echo "🚚 ${project_name} 배포 시작..."
    echo "Source: ${source_path}"
    echo "Target: ${TARGET_HOST}:${target_path}"
    echo "============================================="

    # 대상 PC에 상위 디렉토리가 없으면 생성 (rsync 전에 한 번 시도)
    ssh ${TARGET_USER}@${TARGET_HOST} "mkdir -p ${target_path}"
    
    # rsync 명령:
    # -a: 아카이브 모드 (재귀, 심볼릭 링크 유지, 권한/소유권/타임스탬프 유지)
    # -v: 자세한 정보 출력
    # --delete: 대상에 없는 파일은 삭제 (깨끗한 배포를 위해 사용, 주의!)
    # -z: 파일 압축 전송
    rsync -avz --delete "${source_path}" "${TARGET_USER}@${TARGET_HOST}:${target_path}"

    if [ $? -eq 0 ]; then
        echo "✅ ${project_name} 배포 성공."
    else
        echo "❌ ${project_name} 배포 실패. 오류 코드를 확인하세요."
        exit 1
    fi
}

# --- 배포 실행 ---
echo "⚙️ 외부 PC(${TARGET_HOST})에 배포 환경 준비 중..."

# 1. SpeedPlayer 배포
deploy_project "SpeedPlayer" "${SOURCE_SPEEDPLAYER}"

# 2. SpeedPlayerGui 배포
deploy_project "SpeedPlayerGui" "${SOURCE_SPEEDPLAYERGUI}"

echo "
🎉 모든 프로젝트 배포 완료!
외부 PC의 실행 경로는 다음과 같습니다:
- SpeedPlayer: ${TARGET_DIR}/SpeedPlayer/
- SpeedPlayerGui: ${TARGET_DIR}/SpeedPlayerGui/
"