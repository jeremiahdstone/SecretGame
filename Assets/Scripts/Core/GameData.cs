using System;
using System.Collections.Generic;

[Serializable]
public class GameData
{
    public int money;

    public List<DepositedFrog> discoveredFrogs = new();
    public List<string> unlockedOutfitIds = new();

    public List<CharacterData> characters = new();
}
