using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using BabinikuGPS.Core;

public class HoshiaCharacterAbility : CharacterAbility
{
    // Start is called before the first frame update
    public override double CalculateXValue(double xValue)
    {
        int[] otherLevels = otherCharacterReference == null
            ? System.Array.Empty<int>()
            : otherCharacterReference.ConvertAll(character => character != null ? character.Level : 0).ToArray();
        return xValue + CharacterAbilityBalanceLogic.GetAdditiveBonus(
            "Hoshia", _level, otherLevels, false, 0, EconomyConfig.Default);
    }


}
