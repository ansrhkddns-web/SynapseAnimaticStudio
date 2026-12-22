# 시냅스 애니메틱 스튜디오

**내가 편집하고, 클로드도 편집하고, 타임라인은 하나.** · [English](README.md)

클로드에게 영상 편집을 맡길 때 쓰는 편집 프로그램입니다. 클로드가 만든 **애니메틱**(샷 순서·길이·그림·메모를 적은 파일 하나)을 받아 타임라인에 바로 펼칩니다. 보면서 직접 다듬고 고칠 점을 남기면, 그 내용이 클로드에게 돌아가 다음 판에 들어갑니다.

```
클로드가 애니메틱을 만든다 → 스튜디오에 펼쳐진다 → 내가 다듬고 요청을 남긴다
        ↑                                                       │
        └──────────── 바뀐 점과 요청을 읽어 간다 ←──────────────┘
```

새 판이 와도 내가 손으로 고친 것은 그대로 남습니다. 같은 곳을 둘 다 고쳤으면 내 것을 두고, 그렇게 했다고 알려 줍니다.

작업은 모두 내 컴퓨터 안에서 이루어집니다. 스튜디오는 영상을 어디에도 올리지 않습니다. 다른 사람에게 줄 때는 **프로젝트 → 애니메틱 내보내기**를 쓰세요. 타임라인에 쓴 파일만 새 이름으로 담고, 폴더 경로·기록·요청은 빼고, 생성 프롬프트는 고를 때만 넣습니다.

## 설치

**윈도우 프로그램**: [Releases](https://github.com/ansrhkddns-web/SynapseAnimaticStudio/releases)에서 zip을 받아 모두 풀고 `SynapseAnimaticStudio.exe`를 실행하세요. 웹 화면을 쓰지 않는 네이티브 프로그램입니다(윈도우 10·11, 64비트). Node.js는 들어 있고, 원본 준비에 쓰는 [ffmpeg](https://ffmpeg.org/download.html)는 따로 설치합니다. 서명하지 않은 프로그램이라 처음 켤 때 윈도우가 확인 창을 띄울 수 있습니다.

**클로드 연결**(윈도우·맥·리눅스, Node.js 20.11 이상과 ffmpeg 필요)

```
claude plugin marketplace add ansrhkddns-web/SynapseAnimaticStudio
claude plugin install animatic-studio@synapse-ent
```

그다음 클로드에게 말합니다: *"스튜디오를 열고 D:\내영상 폴더의 파일로 애니메틱을 만들어 줘."*

맥과 리눅스에서는 편집 화면이 브라우저로 열립니다. 크롬이나 엣지를 쓰세요.

자세한 사용법은 [사용 설명서](docs/GUIDE.ko.md)에, 다른 도구에서 애니메틱 파일을 직접 만드는 법은 [애니메틱 형식](docs/ANIMATIC.md)(영어)에 있습니다.

## 업데이트

```
claude plugin marketplace update synapse-ent
claude plugin update animatic-studio@synapse-ent
```

## 라이선스

아직 오픈소스 라이선스를 정하지 않았습니다. 정할 때까지 모든 권리는 제작자에게 있습니다. 함께 들어 있는 외부 소프트웨어는 [각자의 라이선스](THIRD_PARTY.md)를 따릅니다.
