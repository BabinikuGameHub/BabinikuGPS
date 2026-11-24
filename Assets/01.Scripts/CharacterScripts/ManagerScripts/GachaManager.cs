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

    private CharacterSO RollSingleGatcha()
    {
        List<CharacterSO> lv1List = AllCharacterList.Where(x => x.Level == 1).ToList();
        List<CharacterSO> lv2List = AllCharacterList.Where(x => x.Level == 2).ToList();
        List<CharacterSO> lv3List = AllCharacterList.Where(x => x.Level == 3).ToList();

        // 0~100. 등급 추첨도 캐릭터 추첨과 같은 RNG 사용
        int RandomNum = GameManager.Instance.Rand.Next(0, 101);

        List<CharacterSO> RolledList;

        if(RandomNum == 100)
        {
            RolledList = lv3List;
        }else if(RandomNum > 90 &&  RandomNum < 100)
        {
            RolledList = lv2List;
        }
        else
        {
            RolledList = lv1List;
        }


        int num = GameManager.Instance.Rand.Next(RolledList.Count);

        return RolledList[num];

    }

    public CharacterSO RollSingleCharacter()
    {
        int num = GameManager.Instance.Rand.Next(AllCharacterList.Count);

        return AllCharacterList[num];
    }

    public List<CharacterSO> RollMultiCharacter(int num)
    {

        List<CharacterSO> returnList = new();

        for (int i = 0; i < num; i++)
        {
            //int x = GameManager.Instance.Rand.Next(AllCharacterList.Count);

            //returnList.Add(AllCharacterList[x]);

            returnList.Add(RollSingleGatcha());
        }

        return returnList;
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
