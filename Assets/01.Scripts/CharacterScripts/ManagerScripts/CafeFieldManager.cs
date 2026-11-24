using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;

public class CafeFieldManager : MonoBehaviour
{
    public static CafeFieldManager Instance;

    [SerializeField] Camera cafeCamera;

    [SerializeField] Transform charactersParent;
    [SerializeField] private int maxCafeCharacters = 30;
    private List<CafeFieldCharacter> characters = new();
    // Start is called before the first frame update
    private void Awake()
    {
        if (Instance == null || (cafeCamera != null && charactersParent != null))
            Instance = this;
        //characters.AddRange(charactersParent.GetComponentsInChildren<CafeFieldCharacter>());
    }
    //private void OnEnable()
    //{
    //    InitializeWithSaveData();


    //    foreach (var character in characters)
    //    {
    //        character.Init(cafeCamera.transform);
    //    }

    //}


    public void InitializeWithSaveData()
    {
        if (charactersParent == null || GameManager.Instance == null)
            return;

        if(charactersParent.childCount != 0)
        {
            DestroyAllCafeChars();
        }

        Dictionary<CharacterSO, int> characterDict = GameManager.Instance.GetCurrentCharacterDict();
        int spawnedCount = 0;

        foreach( KeyValuePair<CharacterSO, int> character in characterDict )
        {
            if (spawnedCount >= maxCafeCharacters)
                break;

            CharacterSO charSO = character.Key;
            if (charSO == null || charSO.CharacterPrefab == null)
                continue;

            for(int i = 0; i < character.Value; i++)
            {
                if (spawnedCount >= maxCafeCharacters)
                    break;

                GameObject cafeCharacterObject = Instantiate(charSO.CharacterPrefab, charactersParent);
                CafeFieldCharacter charScript = cafeCharacterObject.GetComponent<CafeFieldCharacter>();
                //characters.Add(charScript);

                if (charScript != null)
                    charScript.Init(cafeCamera != null ? cafeCamera.transform : null, charSO);

                spawnedCount++;
            }
        }

        EnsureCafeHud();
    }

    private void EnsureCafeHud()
    {
        if (GameManager.Instance == null || GameManager.Instance.CafePanel == null)
            return;

        GameObject cafeUi = GameManager.Instance.CafePanel;
        CafeHudController hud = cafeUi.GetComponent<CafeHudController>();
        if (hud == null)
            hud = cafeUi.AddComponent<CafeHudController>();
        hud.Initialize(cafeCamera);
    }

    private void DestroyAllCafeChars()
    {
        foreach(Transform cafeCharObject in charactersParent)
        {
            Destroy(cafeCharObject.gameObject);
        }
    }
}
