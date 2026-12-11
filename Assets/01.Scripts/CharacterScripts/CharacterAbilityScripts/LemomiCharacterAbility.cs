using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using BabinikuGPS.Core;

public class LemomiCharacterAbility : CharacterAbility
{
    public override double CalculateXValue(double xValue)
    {
        bool allOtherPinsAreP = otherCharacterReference != null && otherCharacterReference.Count > 0
            && otherCharacterReference.All(character => character != null && character.Type == PinType.ADD);
        return xValue + CharacterAbilityBalanceLogic.GetAdditiveBonus(
            "Lemomi", _level, null, allOtherPinsAreP, 0, EconomyConfig.Default);
    }

}
