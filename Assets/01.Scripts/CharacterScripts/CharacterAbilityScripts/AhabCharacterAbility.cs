using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using BabinikuGPS.Core;

public class AhabCharacterAbility : CharacterAbility
{
    // Start is called before the first frame update
    public override double CalculateXValue(double xValue)
    {
        return xValue + CharacterAbilityBalanceLogic.GetAdditiveBonus(
            "Ahab", _level, null, false, 0, EconomyConfig.Default);
    }
}
