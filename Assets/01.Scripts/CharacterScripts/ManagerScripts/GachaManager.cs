using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class GachaManager : MonoBehaviour
{

    public static GachaManager Instance;

    [SerializeField] private List<CharacterSO> AllCharacterList;


    private void Awake()
    {
        Instance = this;

        // 세이브가 uniqueID를 키로 쓰므로 중복되면 보유 수가 합쳐진다 (SO 복제 시 ID도 복사됨)
        foreach (var group in AllCharacterList.GroupBy(x => x.uniqueID).Where(g => g.Count() > 1))
        {
            Debug.LogError($"CharacterSO uniqueID 중복: {group.Key} ({string.Join(", ", group.Select(x => x.name))})");
        }
    }

    private CharacterSO RollSingleGatcha(int? forcedLevel = null)
    {
        // 등급 추첨도 캐릭터 추첨과 같은 RNG 사용 (Lv1 90% · Lv2 9% · Lv3 1%)
        int level = forcedLevel ?? BabinikuGPS.Core.GachaOddsLogic.RollLevel(GameManager.Instance.Rand);

        List<CharacterSO> RolledList = AllCharacterList.Where(x => x.Level == level).ToList();

        // 해당 등급 후보가 없으면 전체 목록에서 추첨 (빈 리스트 인덱싱 방지)
        if (RolledList.Count == 0)
            RolledList = AllCharacterList;

        int num = GameManager.Instance.Rand.Next(RolledList.Count);

        return RolledList[num];

    }

    public List<CharacterSO> RollMultiCharacter(int num)
    {
        List<CharacterSO> returnList = new();
        BabinikuGPS.Core.GachaPullResult plan = BabinikuGPS.Core.GachaOddsLogic.Roll(
            num, GameManager.Instance.PityCounter, GameManager.Instance.Rand);
        GameManager.Instance.SetPityCounter(plan.PityCounter);
        for (int i = 0; i < plan.Levels.Length; i++)
        {
            returnList.Add(RollSingleGatcha(plan.Levels[i]));
        }
        return returnList;
    }

    public List<CharacterSO> RollGuidedTenPull(out int rolledPityCounter)
    {
        BabinikuGPS.Core.GachaPullResult plan = BabinikuGPS.Core.GachaOddsLogic.Roll(
            10, GameManager.Instance.PityCounter, GameManager.Instance.Rand);
        rolledPityCounter = plan.PityCounter;
        List<CharacterSO> results = new List<CharacterSO>(plan.Levels.Length);
        for (int i = 0; i < plan.Levels.Length; i++)
            results.Add(RollSingleGatcha(plan.Levels[i]));
        bool[] pTypes = BabinikuGPS.Core.GuidedPullLogic.EnsurePAndX(
            results.Select(character => character != null && character.Type == PinType.ADD).ToArray());
        for (int i = 0; i < results.Count; i++)
        {
            if (results[i] != null && (results[i].Type == PinType.ADD) == pTypes[i])
                continue;
            int level = results[i] != null ? results[i].Level : 1;
            PinType requiredType = pTypes[i] ? PinType.ADD : PinType.MULTIPLY;
            List<CharacterSO> candidates = AllCharacterList
                .Where(character => character != null && character.Type == requiredType && character.Level == level)
                .ToList();
            if (candidates.Count == 0)
                candidates = AllCharacterList.Where(character => character != null && character.Type == requiredType).ToList();
            if (candidates.Count > 0)
                results[i] = candidates[GameManager.Instance.Rand.Next(candidates.Count)];
        }
        return results;
    }

    public List<CharacterSO> GetCharacterList()
    {
        return AllCharacterList;
    }

    public CharacterSO GetSOByName(string name)
    {
        return AllCharacterList.FirstOrDefault(x => x.CharacterName.Equals(name));
    }

    public CharacterSO GetSObyID(string ID)
    {
        CharacterSO result = AllCharacterList?.FirstOrDefault(x => x.uniqueID.Equals(ID));

        return result;

    }

    public CharacterSO FindNextLevelSO(CharacterSO current)
    {
        if (current == null || AllCharacterList == null || current.Level >= BabinikuGPS.Core.CharacterPromotionLogic.MaxLevel)
            return null;

        int targetLevel = current.Level + 1;
        string targetBaseName = BabinikuGPS.Core.CharacterPromotionLogic.NormalizeCharacterBaseName(current.CharacterName);
        if (string.IsNullOrEmpty(targetBaseName))
            return null;

        return AllCharacterList.FirstOrDefault(x =>
            x != null &&
            x.Level == targetLevel &&
            string.Equals(
                BabinikuGPS.Core.CharacterPromotionLogic.NormalizeCharacterBaseName(x.CharacterName),
                targetBaseName,
                StringComparison.OrdinalIgnoreCase));
    }
}
