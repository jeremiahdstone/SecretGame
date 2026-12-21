using System;
using System.Collections.Generic;

[Serializable]
public class GameData
{
    public int money;

    public List<string> discoveredFrogIds = new();
    public List<string> unlockedOutfitIds = new();

    public List<CharacterData> characters = new();
}