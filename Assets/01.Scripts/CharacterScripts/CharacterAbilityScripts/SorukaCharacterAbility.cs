using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using BabinikuGPS.Core;

public class SorukaCharacterAbility : CharacterAbility
{
    public override double CalculateXValue(double xValue)
    {
        int matchingLevelCount = otherCharacterReference == null
            ? 0 : otherCharacterReference.Count(character => character != null && character.Level == _level);
        return xValue + CharacterAbilityBalanceLogic.GetAdditiveBonus(
            "Soruka", _level, null, false, matchingLevelCount, EconomyConfig.Default);
    }
}
