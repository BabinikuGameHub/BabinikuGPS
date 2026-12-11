using BabinikuGPS.Core;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class DamingCharacterAbility : CharacterAbility
{
    public override double CalculatePValue(double pValue)
    {
        double AdditionValue = 0;

        if (otherCharacterReference != null && otherCharacterReference.Any(x => x != null && x.Type == PinType.ADD))
        {
            if (_level == 1)
            {
                AdditionValue += EconomyConfig.Default.damingPBonusLv1;
            }
            else if (_level == 2)
            {
                AdditionValue += EconomyConfig.Default.damingPBonusLv2;
            }
            else if (_level == 3)
            {
                AdditionValue += EconomyConfig.Default.damingPBonusLv3;
            }
        }

        return pValue + AdditionValue;
    }
}
