using BabinikuGPS.Core;
using Mapbox.Examples;
using Mapbox.Json;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.TextCore.Text;

public class GameManager : MonoBehaviour
{
    public static GameManager Instance;

    [Header("카메라")]
    public Camera MainCamera;
    public Camera MapCamera;
    public Camera CafeCamera;

    // 현재 렌더 중인 카메라. Camera.main 매 프레임 조회 대신 사용. 카메라 전환 메서드에서만 갱신
    public static Camera ActiveCamera { get; private set; }

    [Header("Prefab")]
    [SerializeField] GameObject _charPrefab;
    [SerializeField] GameObject _popupPrefab;

    [Header("UI Panel")]
    //UI canvas panels
    public GameObject CafePanel;
    public GameObject MapPanel;
    public GameObject GachaPanel;
    public GameObject CommonPanel;


    [SerializeField] private GameObject _charHolder;
    [SerializeField] private long _currentScore;

    [SerializeField] private Dictionary<CharacterSO, int> _currentCharacters = new();

    public UnityEvent ScoreUpdate;

    public System.Random Rand = new();

    private PlayerData _playerData;
    private string saveFilePath;

    private DateTime _lastResetTime;

    public DateTime LastResetTime
    {
        get
        {
            // DateTime은 struct라 null이 될 수 없다. 기록이 없으면(첫 실행) 지금을 초기화 시각으로 삼는다
            if(_lastResetTime == default)
            {
                _lastResetTime = DateTime.Now;
            }

            return _lastResetTime;
        }

        set
        {
            _lastResetTime = value;
        }
    }

    private int _resolveNum = 1;
    private PlayerLifetimeRecords _lifetimeRecords = new();
    private bool _hasCompletedTutorial;
    private long _lastCafeClaimUtcTicks;
    private int _pityCounter;
    private int _fanTokens;
    private bool _freeGuidedPullUsed;
    private DateTime _creationResetDay;
    private HashSet<string> _claimedSpotIdsToday = new();
    private TerritoryHistory _territoryHistory = new();

    public event Action CharacterRosterChanged;
    public event Action ClaimedSpotsChanged;
    public event Action TerritoryChanged;
    public event Action<int> PityCounterChanged;

    public PlayerLifetimeRecords LifetimeRecords => _lifetimeRecords;
    public TerritoryHistory TerritoryHistory => _territoryHistory;
    public bool HasCompletedTutorial => _hasCompletedTutorial;
    public bool IsSaveLoaded { get; private set; }
    public long LastCafeClaimUtcTicks => _lastCafeClaimUtcTicks;
    public int PityCounter => _pityCounter;
    public int FanTokens => _fanTokens;
    public bool FreeGuidedPullUsed => _freeGuidedPullUsed;
    public DateTime CreationResetDay => _creationResetDay;
    public IReadOnlyCollection<string> ClaimedSpotIdsToday => _claimedSpotIdsToday;

    public bool HasClaimedSpotToday(string spotId)
    {
        return !string.IsNullOrEmpty(spotId) && _claimedSpotIdsToday.Contains(spotId);
    }

    public HashSet<string> CopyClaimedSpotIdsToday()
    {
        return new HashSet<string>(_claimedSpotIdsToday);
    }

    private void Awake()
    {
        Instance = this;
        ActiveCamera = Camera.main;
        HideMapWorldFromNonMapCameras();
    }

    // Beacons and the triangle overlay live under the always-active MapPOIManager, so without this
    // the Cafe/Gacha cameras draw them on top of their own scenes.
    private void HideMapWorldFromNonMapCameras()
    {
        int poiLayer = LayerMask.NameToLayer("POI");
        if (poiLayer < 0)
            return;

        if (MainCamera != null)
            MainCamera.cullingMask &= ~(1 << poiLayer);
        if (CafeCamera != null)
            CafeCamera.cullingMask &= ~(1 << poiLayer);
    }

    private void Start()
    {
        saveFilePath = Path.Combine(Application.persistentDataPath, "playerData.json");
        LoadProgress();
        IsSaveLoaded = true;
        LocalNotificationManager.Instance?.RefreshSchedule();

        if (CafeFieldManager.Instance != null)
            CafeFieldManager.Instance.InitializeWithSaveData();

        InvokeRepeating("CheckResetTime", 0f, 60f);
        if (_freeGuidedPullUsed)
            TutorialOverlayScript.ShowIfNeeded();
        else if (ShouldAutoStartFreeGuidedPull)
            StartCoroutine(BeginFreeGuidedPull());
    }

    private IEnumerator BeginFreeGuidedPull()
    {
        yield return null;
        BottomMenuScript bottomMenu = FindObjectOfType<BottomMenuScript>(true);
        if (bottomMenu == null || GachaManager.Instance == null)
            yield break;
        bottomMenu.OnGachaButtonClick();
        yield return null;
        GachaButtonScript gachaButton = FindObjectOfType<GachaButtonScript>(true);
        if (gachaButton != null)
            gachaButton.RollFreeGuidedGacha();
    }

    public bool CompleteFreeGuidedPull(List<CharacterSO> characters, int rolledPityCounter)
    {
        if (_saveWriteBlocked || characters == null
            || !GuidedPullLogic.TryCommitResult(_freeGuidedPullUsed, characters.Count, _pityCounter,
                rolledPityCounter, out int committedPity))
            return false;
        SetPityCounter(committedPity);
        _freeGuidedPullUsed = true;
        AddObtainedCharacters(characters);
        SaveProgress();
        return true;
    }

    //초기화 관련
    //일일 초기화 매커니즘
    // 일단 초기화 -> 초기화시간 기록 및 초기화한 사실(_hasReset) 기록 -> 게임 매 분(update나 invoke repeating 활용) 마다 체크 -> 아직 하루가 안 지났으면 그냥 return -> 4시가 지났다면 _hasReset을 false로 지정
    // -> _hasReset == false 면 초기화 


    void CheckResetTime()
    {

        if (IsResetTime(LastResetTime))
        {
            LastResetTime = DateTime.Now;
            newDayReset();
        }

    }

    bool IsResetTime(DateTime lastTime)
    {
        return DailyResetSchedule.IsResetDue(lastTime, DateTime.Now);
    }

    void ResetResolveNum()
    {
        _resolveNum = 1;
    }

    void ResetPOI()
    {
        _playerData.ResetPOI();
    }

    public void newDayReset()
    {
        ResetResolveNum();
        ResetPOI();
        _claimedSpotIdsToday.Clear();
        ClaimedSpotsChanged?.Invoke();

        SaveProgress();
        LocalNotificationManager.Instance?.RefreshSchedule();

        PopupMessage("초기화 완료!");
    }

    //세이브 로드 관련
    public void SaveProgress()
    {
        // Before LoadProgress finishes the in-memory state is empty and would overwrite the real save.
        if (!IsSaveLoaded || _saveWriteBlocked)
            return;

        PlayerData.SaveProgress(
            _currentScore,
            _currentCharacters,
            LastResetTime,
            _lifetimeRecords,
            _hasCompletedTutorial,
            _lastCafeClaimUtcTicks,
            _claimedSpotIdsToday);

    }

    public void LoadProgress()
    {
        _playerData = PlayerData.LoadProgress();
    }

    public void SetCafeAndSpotData(long lastCafeClaimUtcTicks, IEnumerable<string> claimedSpotIds)
    {
        _lastCafeClaimUtcTicks = Math.Max(0L, lastCafeClaimUtcTicks);
        _claimedSpotIdsToday = claimedSpotIds != null
            ? new HashSet<string>(claimedSpotIds.Where(id => !string.IsNullOrEmpty(id)))
            : new HashSet<string>();
        ClaimedSpotsChanged?.Invoke();
    }

    public void SetEconomySaveData(int pityCounter, DateTime creationResetDay, bool freeGuidedPullUsed, int fanTokens)
    {
        SetPityCounter(pityCounter);
        _creationResetDay = creationResetDay == default
            ? DailyResetSchedule.GetLatestResetBoundary(DateTime.Now) : creationResetDay;
        _freeGuidedPullUsed = freeGuidedPullUsed;
        _fanTokens = Math.Max(0, fanTokens);
    }

    public void SetPityCounter(int value)
    {
        int safeValue = Math.Max(0, value);
        if (_pityCounter == safeValue) return;
        _pityCounter = safeValue;
        PityCounterChanged?.Invoke(_pityCounter);
    }

    public void SetLifetimeData(PlayerLifetimeRecords records, bool hasCompletedTutorial)
    {
        _lifetimeRecords = records ?? new PlayerLifetimeRecords();
        _hasCompletedTutorial = hasCompletedTutorial;
    }

    public void MarkTutorialCompleted()
    {
        if (_hasCompletedTutorial)
            return;

        _hasCompletedTutorial = true;
        SaveProgress();
        LocalNotificationManager.Instance?.OnTutorialCompleted();
    }

    public void RecordTriangleSettlement(long totalScore, double areaSqM)
    {
        _lifetimeRecords ??= new PlayerLifetimeRecords();
        _lifetimeRecords.RecordSettlement(totalScore, areaSqM);
    }

    // M7: every settled triangle is kept (corners, date, score) so the world map can show past territory
    public void RecordTerritory(
        double lat1, double lon1,
        double lat2, double lon2,
        double lat3, double lon3,
        long totalScore)
    {
        _territoryHistory ??= new TerritoryHistory();
        string today = TerritoryHistory.FormatGameDayDate(DateTime.Now);
        if (_territoryHistory.Add(lat1, lon1, lat2, lon2, lat3, lon3, today, totalScore))
            TerritoryChanged?.Invoke();
    }

    public void SetTerritoryHistory(TerritoryHistory history)
    {
        _territoryHistory = history ?? new TerritoryHistory();
        TerritoryChanged?.Invoke();
    }
    
    public void SetPoints(long points)
    {
        _currentScore = Math.Max(0L, points);
        ScoreUpdate?.Invoke();
    }

    // 키 = CharacterSO.uniqueID. 세이브에 없는 캐릭터는 0개, 세이브에만 있는(삭제된) 캐릭터는 무시
    public void SetCharacters(Dictionary<string, int> characters)
    {
        Dictionary<CharacterSO, int> newDict = new();

        foreach (CharacterSO characterSO in GachaManager.Instance.GetCharacterList())
        {
            int count = 0;
            if (characters != null)
                characters.TryGetValue(characterSO.uniqueID, out count);

            newDict[characterSO] = Math.Max(0, count);
        }

        _currentCharacters = newDict;
    }

    public void SetLastResetTime(DateTime lastResetTime) { LastResetTime = lastResetTime;}

    public int GetResolveNum() => _resolveNum;
    public void SetResolveNum(int resolveNum) { _resolveNum = resolveNum; }

    private void OnApplicationQuit()
    {
        SaveProgress();
    }

    // Android often kills a backgrounded app without ever calling OnApplicationQuit.
    private void OnApplicationPause(bool paused)
    {
        if (paused)
            SaveProgress();
    }

    // Latest state known to be on disk (loaded, then every successful save).
    internal PlayerData LoadedPlayerData => _playerData;
    internal void RememberSavedData(PlayerData data) => _playerData = data;

    public const string SaveFailedMessage = "저장에 실패했습니다. 저장 공간을 확인해 주세요.";

    internal void NotifySaveFailed()
    {
        if (CommonPanel != null && _popupPrefab != null)
            PopupMessage(SaveFailedMessage);
    }

    //카메라 전환 관련
    public void SwitchToMainCamera()
    {
        MainCamera.tag = "MainCamera";
        MapCamera.tag = "Untagged";
        CafeCamera.tag = "Untagged";
        ActiveCamera = MainCamera;
    }

    public void SwitchToMapCamera()
    {
        MainCamera.tag = "Untagged";
        MapCamera.tag = "MainCamera";
        CafeCamera.tag = "Untagged";
        ActiveCamera = MapCamera;
    }

    public void SwitchToCafeCamera()
    {
        MainCamera.tag = "Untagged";
        MapCamera.tag = "Untagged";
        CafeCamera.tag = "MainCamera";
        ActiveCamera = CafeCamera;
    }


    //점수 계산 관련
    public void AddScore(long addedScore)
    {
        _currentScore = PinScoringEngine.SaturatingAddNonNegative(_currentScore, addedScore);
        ScoreUpdate.Invoke();
    }

    public void SubtractScore(long removedScore)
    {
        long safeRemoved = Math.Max(0L, removedScore);
        _currentScore = safeRemoved >= _currentScore ? 0L : _currentScore - safeRemoved;
        ScoreUpdate.Invoke();
    }

    public long GetScore()
    {
        return _currentScore;
    }

    public Dictionary<CharacterSO, int> GetCurrentCharacterDict()
    {
        return _currentCharacters;
    }

    public bool CalculateResolve()
    {
        if(_resolveNum > 0)
        {
            _resolveNum--;
            return true;
        }
        else
        {
            return false;
        }
    }

    //캐릭터 습득,손실 관련
    public void UseCharacter(CharacterSO charSO)
    {
        if(!_currentCharacters.ContainsKey(charSO))
        {
            return;
        }
        else
        {
            int charNum = _currentCharacters[charSO];
            charNum--;

            _currentCharacters[charSO] = charNum;
        }
    }

    public int GetOwnedCharacterCount(CharacterSO charSO)
    {
        if (charSO == null || !_currentCharacters.TryGetValue(charSO, out int owned))
            return 0;
        return Mathf.Max(0, owned);
    }

    public int GetAvailableCharacterCount(CharacterSO charSO)
    {
        if (charSO == null || !_currentCharacters.TryGetValue(charSO, out int owned))
            return 0;
        int deployed = MapPOIManager.Instance != null ? MapPOIManager.Instance.GetDeployedCount(charSO) : 0;
        return Mathf.Max(0, owned - deployed);
    }

    public void AddObtainedCharacters(List<CharacterSO> CharacterList)
    {
        if (CharacterList == null || CharacterList.Count == 0)
            return;

        if (_lastCafeClaimUtcTicks <= 0L)
            _lastCafeClaimUtcTicks = DateTime.UtcNow.Ticks;

        foreach(CharacterSO addingCharacter in CharacterList)
        {
            if (addingCharacter == null)
                continue;

            if (_currentCharacters.ContainsKey(addingCharacter))
            {
                _currentCharacters[addingCharacter]++;

            }
            else
            {
                _currentCharacters.Add(addingCharacter, 1);
            }

            ConvertExcessLevelThreeCopies(addingCharacter);
        }

        if (CafeFieldManager.Instance != null && CafeFieldManager.Instance.gameObject.activeInHierarchy)
            CafeFieldManager.Instance.InitializeWithSaveData();

        CharacterRosterChanged?.Invoke();
    }

    private void ConvertExcessLevelThreeCopies(CharacterSO character)
    {
        if (character == null || character.Level != CharacterPromotionLogic.MaxLevel)
            return;
        int owned = GetOwnedCharacterCount(character);
        int deployed = MapPOIManager.Instance != null ? MapPOIManager.Instance.GetDeployedCount(character) : 0;
        int convertible = FanTokenLogic.GetConvertibleCopies(character.Level, owned, deployed);
        if (convertible <= 0) return;
        _currentCharacters[character] = owned - convertible;
        _fanTokens = (int)Math.Min(int.MaxValue, (long)_fanTokens + convertible);
    }

    public bool TryPromoteCharacter(CharacterSO sourceSO, out CharacterSO nextLevelSO)
    {
        nextLevelSO = null;
        if (sourceSO == null || GachaManager.Instance == null)
            return false;

        nextLevelSO = GachaManager.Instance.FindNextLevelSO(sourceSO);
        int sourceOwned = GetOwnedCharacterCount(sourceSO);
        int deployed = MapPOIManager.Instance != null ? MapPOIManager.Instance.GetDeployedCount(sourceSO) : 0;
        int targetOwned = nextLevelSO != null ? GetOwnedCharacterCount(nextLevelSO) : 0;

        if (!CharacterPromotionLogic.TryComputePromotion(
            sourceSO.Level,
            sourceOwned,
            deployed,
            targetOwned,
            nextLevelSO != null,
            out int nextSourceOwned,
            out int nextTargetOwned))
        {
            return false;
        }

        _currentCharacters[sourceSO] = nextSourceOwned;
        _currentCharacters[nextLevelSO] = nextTargetOwned;
        ConvertExcessLevelThreeCopies(nextLevelSO);

        if (CafeFieldManager.Instance != null && CafeFieldManager.Instance.gameObject.activeInHierarchy)
            CafeFieldManager.Instance.InitializeWithSaveData();

        SaveProgress();
        CharacterRosterChanged?.Invoke();
        return true;
    }

    public int GetCafeHourlyRate()
    {
        if (_currentCharacters == null || _currentCharacters.Count == 0)
            return 0;

        List<CafeRosterEntry> roster = new List<CafeRosterEntry>(_currentCharacters.Count);
        foreach (KeyValuePair<CharacterSO, int> pair in _currentCharacters)
        {
            if (pair.Key == null || pair.Value <= 0)
                continue;

            roster.Add(new CafeRosterEntry(pair.Key.Level, pair.Value));
        }

        return CafeIdleBonusLogic.ComputeHourlyRate(roster);
    }

    public CafeIdleStatus GetCafeIdleStatus()
    {
        return CafeIdleBonusLogic.Evaluate(
            _lastCafeClaimUtcTicks,
            DateTime.UtcNow.Ticks,
            GetCafeHourlyRate());
    }

    public int ClaimCafeIdleBonus()
    {
        CafeIdleStatus status = GetCafeIdleStatus();
        if (!status.CanClaim || status.PendingPoints <= 0)
            return 0;

        _lastCafeClaimUtcTicks = DateTime.UtcNow.Ticks;
        AddScore(status.PendingPoints);
        SaveProgress();
        LocalNotificationManager.Instance?.RefreshSchedule();
        return status.PendingPoints;
    }

    public void MarkSpotsClaimedToday(IEnumerable<string> spotIds)
    {
        if (spotIds == null)
            return;

        bool changed = false;
        foreach (string spotId in spotIds)
        {
            if (!string.IsNullOrEmpty(spotId) && _claimedSpotIdsToday.Add(spotId))
                changed = true;
        }

        if (changed)
            ClaimedSpotsChanged?.Invoke();
    }

    //공용

    public void PopupMessage(string message)
    {
        GameObject popup = Instantiate(_popupPrefab, CommonPanel.transform);
        ScorePopupScript scorePopupScript = popup.GetComponent<ScorePopupScript>();
        scorePopupScript.PopupEvent(message);
    }

    public void PopupMessage(long score)
    {
        GameObject popup = Instantiate(_popupPrefab, CommonPanel.transform);
        ScorePopupScript scorePopupScript = popup.GetComponent<ScorePopupScript>();
        scorePopupScript.PopupScoreEvent(score);
    }

    public void PopupSettlementBreakdown(PinScoreBreakdown breakdown, DailyDepthSettlementSummary depthSummary,
        long totalScore, bool firstWeekBoostActive = false)
    {
        GameObject popup = Instantiate(_popupPrefab, CommonPanel.transform);
        ScorePopupScript scorePopupScript = popup.GetComponent<ScorePopupScript>();
        scorePopupScript.PopupSettlementBreakdown(breakdown, depthSummary, totalScore, firstWeekBoostActive);
    }

    // 최신 버전 세이브를 불러온 세션에서는 디스크를 덮어쓰지 않는다
    public const string NewerSaveMessage = "더 최신 버전의 저장 파일입니다. 앱을 업데이트해 주세요.";
    private bool _saveWriteBlocked;
    public bool IsSaveWriteBlocked => _saveWriteBlocked;
    public bool ShouldAutoStartFreeGuidedPull => !_freeGuidedPullUsed && !_saveWriteBlocked;
    public bool CanLeaveGacha => _freeGuidedPullUsed || _saveWriteBlocked;

    public void BlockSaveWrites()
    {
        _saveWriteBlocked = true;
    }
}

[System.Serializable]
public class PlayerData
{
    // 세이브 포맷 버전. 1 이하 = 배열, 2 = uniqueID+결산, 3 = 누적기록+튜토리얼, 4 = 카페 방치+오늘의 방송스팟, 5 = 결산한 삼각형 기록(영토), 6 = long 포인트 + 원자적 저장
    public const int CURRENT_VERSION = SaveFileStore.CurrentSaveVersion;

    public int version;
    public long points;
    // 캐릭터 보유 수. 키 = CharacterSO.uniqueID
    public Dictionary<string, int> characters;
    // 구버전 필드. 마이그레이션 때 읽기만 하고 더 이상 쓰지 않는다
    public int[] currentCharacters;
    public List<POICharacterData> poiData;
    public DateTime ResetTime;
    public int RemainingPins;
    public int MaxPins;
    public bool HasResolvedToday;
    public int totalTrianglesSettled;
    public long bestSingleDayScore;
    public double largestTriangleAreaSqM;
    public long totalPointsEarned;
    public bool hasCompletedTutorial;
    public DateTime creationResetDay;
    public int pityCounter;
    public bool freeGuidedPullUsed;
    public int fanTokens;
    public long lastCafeClaimUtcTicks;
    public List<string> claimedSpotIdsToday;
    // v5: 결산한 삼각형 전부(꼭짓점 3개, 날짜, 점수). v1~v4 세이브에는 없으므로 null로 읽힌다
    public List<TerritoryRecord> territories;

    public void ResetPOI()
    {
        poiData = new();
        claimedSpotIdsToday = new();
        MapPOIManager.Instance.ResetPOIs();
    }

    public static void SaveProgress(long currentScore, Dictionary<CharacterSO, int> currentCharacters, DateTime LastResetTime)
    {
        PlayerLifetimeRecords records = GameManager.Instance != null ? GameManager.Instance.LifetimeRecords : null;
        bool tutorialDone = GameManager.Instance != null && GameManager.Instance.HasCompletedTutorial;
        long cafeTicks = GameManager.Instance != null ? GameManager.Instance.LastCafeClaimUtcTicks : 0L;
        IReadOnlyCollection<string> claimedSpots = GameManager.Instance != null ? GameManager.Instance.ClaimedSpotIdsToday : null;
        SaveProgress(currentScore, currentCharacters, LastResetTime, records, tutorialDone, cafeTicks, claimedSpots);
    }

    public static void SaveProgress(
        long currentScore,
        Dictionary<CharacterSO, int> currentCharacters,
        DateTime LastResetTime,
        PlayerLifetimeRecords lifetimeRecords,
        bool tutorialDone)
    {
        long cafeTicks = GameManager.Instance != null ? GameManager.Instance.LastCafeClaimUtcTicks : 0L;
        IReadOnlyCollection<string> claimedSpots = GameManager.Instance != null ? GameManager.Instance.ClaimedSpotIdsToday : null;
        SaveProgress(currentScore, currentCharacters, LastResetTime, lifetimeRecords, tutorialDone, cafeTicks, claimedSpots);
    }

    public static void SaveProgress(
        long currentScore,
        Dictionary<CharacterSO, int> currentCharacters,
        DateTime LastResetTime,
        PlayerLifetimeRecords lifetimeRecords,
        bool tutorialDone,
        long lastCafeClaimUtcTicks,
        IEnumerable<string> claimedSpots)
    {
        if (GameManager.Instance != null && GameManager.Instance.IsSaveWriteBlocked)
        {
            Debug.LogWarning("[PlayerData] Save writes are blocked because a newer-version save was loaded.");
            return;
        }

        Dictionary<string, int> characterCounts = new();
        foreach (KeyValuePair<CharacterSO, int> pair in currentCharacters)
        {
            characterCounts[pair.Key.uniqueID] = pair.Value;
        }

        PlayerLifetimeRecords safeRecords = lifetimeRecords ?? new PlayerLifetimeRecords();

        // The pin manager can be torn down before the quit-time save; keep the last known pins then.
        MapPOIManager pins = MapPOIManager.Instance;
        PlayerData previous = GameManager.Instance.LoadedPlayerData;

        PlayerData data = new PlayerData
        {
            version = CURRENT_VERSION,
            points = currentScore,
            characters = characterCounts,
            poiData = pins != null ? pins.GetPOIDatas() : previous?.poiData ?? new List<POICharacterData>(),
            ResetTime = LastResetTime,
            RemainingPins = pins != null ? pins.RemainingPin : previous?.RemainingPins ?? 3,
            MaxPins = pins != null ? pins.MaxPin : previous?.MaxPins ?? 3,
            HasResolvedToday = GameManager.Instance.GetResolveNum() <= 0,
            totalTrianglesSettled = safeRecords.TotalTrianglesSettled,
            bestSingleDayScore = safeRecords.BestSingleDayScore,
            largestTriangleAreaSqM = safeRecords.LargestTriangleAreaSqM,
            totalPointsEarned = safeRecords.TotalPointsEarned,
            hasCompletedTutorial = tutorialDone,
            lastCafeClaimUtcTicks = lastCafeClaimUtcTicks,
            claimedSpotIdsToday = claimedSpots != null ? claimedSpots.Where(s => !string.IsNullOrEmpty(s)).Distinct().ToList() : new List<string>(),
            creationResetDay = GameManager.Instance.CreationResetDay,
            pityCounter = GameManager.Instance.PityCounter,
            freeGuidedPullUsed = GameManager.Instance.FreeGuidedPullUsed,
            fanTokens = GameManager.Instance.FanTokens,
            territories = GameManager.Instance.TerritoryHistory != null
                ? GameManager.Instance.TerritoryHistory.ToSaveData()
                : new List<TerritoryRecord>(),
        };


        string json = JsonConvert.SerializeObject(data);


        string saveFilePath = Path.Combine(Application.persistentDataPath, "playerData.json");
        try
        {
            SaveFileStore.WriteAtomic(saveFilePath, json);
        }
        catch (Exception ex)
        {
            // Callers have already applied the pin/score change; let them finish and tell the player.
            Debug.LogWarning($"[PlayerData] Save failed ({ex.GetType().Name}): {ex.Message}");
            GameManager.Instance.NotifySaveFailed();
            return;
        }
        GameManager.Instance.RememberSavedData(data);

    }


    public static PlayerData LoadProgress()
    {
        string saveFilePath = Path.Combine(Application.persistentDataPath, "playerData.json");

        SaveLoadResult<PlayerData> result = SaveFileStore.LoadWithRecovery<PlayerData>(
            saveFilePath,
            json => JsonConvert.DeserializeObject<PlayerData>(json),
            data => data.version);

        PlayerData playerData;
        switch (result.Status)
        {
            case SaveLoadStatus.Ok:
                playerData = result.Data;
                break;

            case SaveLoadStatus.RecoveredFromBackup:
                playerData = result.Data;
                NotifyAfterLoad("저장 파일이 손상되어 백업에서 복구했습니다.");
                break;

            case SaveLoadStatus.QuarantinedCorrupt:
                Debug.LogWarning($"[PlayerData] Corrupt save quarantined: {result.QuarantinedPath} ({result.ErrorMessage})");
                playerData = CreateDefaultNewSave();
                NotifyAfterLoad("저장 파일을 불러올 수 없어 새 데이터로 시작합니다. (손상 파일 보관됨)");
                break;

            case SaveLoadStatus.NewerVersionDetected:
                Debug.LogWarning($"[PlayerData] Save version {result.DetectedVersion} is newer than {CURRENT_VERSION}; writes disabled.");
                playerData = result.Data;
                GameManager.Instance.BlockSaveWrites();
                NotifyAfterLoad(GameManager.NewerSaveMessage);
                break;

            default:
                playerData = CreateDefaultNewSave();
                break;
        }

        playerData.MigrateIfNeeded();
        playerData.ApplyData();
        return playerData;
    }

    private static void NotifyAfterLoad(string message)
    {
        if (GameManager.Instance != null)
            GameManager.Instance.StartCoroutine(PopupNextFrame(message));
    }

    // 로드 시점에는 CommonPanel/팝업 프리팹이 아직 준비되지 않았을 수 있어 한 프레임 뒤에 띄운다
    private static IEnumerator PopupNextFrame(string message)
    {
        yield return null;
        if (GameManager.Instance != null)
            GameManager.Instance.PopupMessage(message);
    }

    private static PlayerData CreateDefaultNewSave()
    {
        return new PlayerData
        {
            version = CURRENT_VERSION,
            points = EconomyConfig.Default.newSavePoints,
            characters = new Dictionary<string, int>(),
            poiData = new List<POICharacterData>(),
            ResetTime = DateTime.Now,
            creationResetDay = DailyResetSchedule.GetLatestResetBoundary(DateTime.Now),
            pityCounter = 0,
            freeGuidedPullUsed = false,
            fanTokens = 0,
            RemainingPins = 3,
            MaxPins = 3,
            HasResolvedToday = false,
            hasCompletedTutorial = false,
            lastCafeClaimUtcTicks = 0L,
            claimedSpotIdsToday = new List<string>(),
            territories = new List<TerritoryRecord>(),
        };
    }

    // 구버전 세이브(인덱스 배열/v2/v3)를 순차적으로 최신 포맷으로 마이그레이션
    public void MigrateIfNeeded()
    {
        if (version >= CURRENT_VERSION)
            return;

        if (version < 7)
        {
            PlayerData fresh = CreateDefaultNewSave();
            points = fresh.points;
            characters = fresh.characters;
            currentCharacters = null;
            poiData = fresh.poiData;
            ResetTime = fresh.ResetTime;
            RemainingPins = fresh.RemainingPins;
            MaxPins = fresh.MaxPins;
            HasResolvedToday = false;
            totalTrianglesSettled = 0;
            bestSingleDayScore = 0;
            largestTriangleAreaSqM = 0;
            totalPointsEarned = 0;
            hasCompletedTutorial = false;
            lastCafeClaimUtcTicks = 0;
            claimedSpotIdsToday = fresh.claimedSpotIdsToday;
            territories = fresh.territories;
            creationResetDay = fresh.creationResetDay;
            pityCounter = 0;
            freeGuidedPullUsed = false;
            fanTokens = 0;
            version = CURRENT_VERSION;
            return;
        }

    }

    public void ApplyData()
    {
        GameManager.Instance.SetPoints(points);
        GameManager.Instance.SetCharacters(characters);
        GameManager.Instance.SetLastResetTime(ResetTime);
        GameManager.Instance.SetResolveNum(HasResolvedToday ? 0 : 1);
        GameManager.Instance.SetCafeAndSpotData(lastCafeClaimUtcTicks, claimedSpotIdsToday);
        GameManager.Instance.SetEconomySaveData(pityCounter, creationResetDay, freeGuidedPullUsed, fanTokens);
        GameManager.Instance.SetLifetimeData(
            new PlayerLifetimeRecords(
                totalTrianglesSettled,
                bestSingleDayScore,
                largestTriangleAreaSqM,
                totalPointsEarned),
            hasCompletedTutorial);
        GameManager.Instance.SetTerritoryHistory(TerritoryHistory.FromSaveData(territories));
        MapPOIManager.Instance.SetLocations(poiData);

        if (MaxPins < 3)
        {
            MapPOIManager.Instance.MaxPin = 3;
            MapPOIManager.Instance.RemainingPin = 3;

        }
        else
        {
            MapPOIManager.Instance.RemainingPin = RemainingPins;
            MapPOIManager.Instance.MaxPin = MaxPins;
        }

    }

}
