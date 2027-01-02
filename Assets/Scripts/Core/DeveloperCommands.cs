using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

internal sealed class DeveloperCommands
{
    private sealed class Command
    {
        internal readonly string Name, Arguments, Description;
        internal readonly Func<string, string> Run;

        internal Command(string name, string arguments, string description, Func<string, string> run)
        {
            Name = name;
            Arguments = arguments;
            Description = description;
            Run = run;
        }

        internal string Syntax => Arguments == null ? Name : $"{Name} {Arguments}";
    }

    private readonly List<Command> commands = new();

    internal DeveloperCommands(Action clear)
    {
        Add("help", null, "List command syntax.", _ => string.Join("\n", commands.Select(c => $"{c.Syntax}  —  {c.Description}")));
        Add("money add", "<amount>", "Add to the shared wallet.", value => Money(value, true));
        Add("money set", "<amount>", "Set the shared wallet balance.", value => Money(value, false));
        Add("outfit unlock", "<id|all>", "Unlock outfits.", id => Outfit(id, true));
        Add("outfit lock", "<id|all>", "Lock outfits and unequip them if worn.", id => Outfit(id, false));
        Add("outfit list", null, "List outfit IDs and unlock states.", _ => ListOutfits());
        Add("duck discover", "<id>", "Discover a duck.", DiscoverDuck);
        Add("duck unlock", "<id|all>", "Discover and purchase ducks for free.", id => DuckOwnership(id, true));
        Add("duck lock", "<id|all>", "Reset ducks to undiscovered.", id => DuckOwnership(id, false));
        Add("duck equip", "<id>", "Equip a purchased duck.", id => DuckEquipment(id, true));
        Add("duck unequip", "<id>", "Unequip a purchased duck.", id => DuckEquipment(id, false));
        Add("duck list", null, "List duck IDs and states.", _ => ListDucks());
        Add("frog discover", "all", "Discover both sizes of every frog.", DiscoverFrogs);
        Add("time add", "<seconds>", "Add seconds to the current run.", value => SetTime(value, true));
        Add("time set", "<seconds>", "Set the remaining run time.", value => SetTime(value, false));
        Add("time freeze", null, "Toggle the current run's countdown.", _ => FreezeTime());
        Add("clear", null, "Clear console output.", _ => { clear(); return null; });
    }

    private void Add(string name, string arguments, string description, Func<string, string> run) =>
        commands.Add(new Command(name, arguments, description, run));

    internal string Execute(string line)
    {
        var words = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return null;
        string prefix = words.Length > 1 ? words[0] + " " + words[1] : words[0];
        var command = commands.Find(entry => Matches(entry.Name, prefix)) ??
            commands.Find(entry => Matches(entry.Name, words[0]));
        if (command == null) return $"Error: Unknown command '{prefix}'. Type help for syntax.";

        int argumentIndex = command.Name.Contains(' ') ? 2 : 1;
        if (words.Length != argumentIndex + (command.Arguments == null ? 0 : 1))
            return $"Error: Usage: {command.Syntax}";
        return command.Run(command.Arguments == null ? null : words[argumentIndex]);
    }

    private static bool Matches(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
    private static bool TryAmount(string input, out int amount) =>
        int.TryParse(input, NumberStyles.None, CultureInfo.InvariantCulture, out amount);

    private static string Money(string input, bool add)
    {
        if (!TryAmount(input, out int amount)) return "Error: Enter a non-negative whole amount.";
        long balance = add ? (long)GameSession.BankedMoney + amount : amount;
        if (balance > int.MaxValue) return "Error: The balance would exceed the wallet limit.";
        GameSession.SetBankedMoney((int)balance);
        return $"Shared wallet balance: ${balance:N0}.";
    }

    private static IEnumerable<OutfitData> Outfits() =>
        (ProgressCatalog.Load()?.PlayerTemplate?.Outfits ?? Array.Empty<OutfitData>())
        .Where(outfit => outfit != null && outfit.controller != null && !string.IsNullOrWhiteSpace(outfit.outfitId));

    private static string ListOutfits()
    {
        var outfits = Outfits().ToArray();
        if (outfits.Length == 0) return "Error: No outfit definitions are available.";
        return string.Join("\n", outfits.Select(outfit =>
        {
            string state = PlayerCharacter.IsStandardOutfit(outfit) ? "unlocked (standard)" :
                PlayerCharacter.IsUnlocked(outfit) ? "unlocked" : "locked";
            return $"{outfit.outfitId}: {state}";
        }));
    }

    private static string Outfit(string id, bool unlocked)
    {
        var outfits = Outfits().ToArray();
        if (outfits.Length == 0) return "Error: No outfit definitions are available.";
        if (Matches(id, "all"))
        {
            int count = PlayerCharacter.OverrideOutfitUnlocks(outfits, unlocked);
            return $"{count} outfit(s) {(unlocked ? "unlocked" : "locked")}. Standard outfits are always available.";
        }
        var outfit = Array.Find(outfits, entry => Matches(entry.outfitId, id));
        if (outfit == null) return $"Error: Unknown outfit '{id}'. Use outfit list.";
        if (!unlocked && PlayerCharacter.IsStandardOutfit(outfit))
            return $"Error: {outfit.outfitId} is a standard outfit and is always available.";
        PlayerCharacter.OverrideOutfitUnlocks(new[] { outfit }, unlocked);
        return $"{outfit.outfitId} is {(unlocked ? "unlocked" : "locked")}.";
    }

    private static IEnumerable<Duck> Ducks(DuckCatalog catalog) =>
        catalog.Ducks.Where(duck => duck != null && !string.IsNullOrWhiteSpace(duck.Id));

    private static string ListDucks()
    {
        var catalog = DuckCatalog.Load();
        if (catalog == null) return "Error: The duck catalog is unavailable.";
        var ducks = Ducks(catalog).ToArray();
        if (ducks.Length == 0) return "Error: No duck definitions are available.";
        return string.Join("\n", ducks.Select(duck =>
            $"{duck.Id}: {(duck.Enabled ? "equipped" : duck.Purchased ? "purchased" : duck.Discovered ? "discovered" : "undiscovered")}"));
    }

    private static string DiscoverDuck(string id)
    {
        var catalog = DuckCatalog.Load();
        if (catalog == null) return "Error: The duck catalog is unavailable.";
        var duck = Ducks(catalog).FirstOrDefault(entry => Matches(entry.Id, id));
        if (duck == null) return $"Error: Unknown duck '{id}'. Use duck list.";
        if (!DuckCatalog.Discover(duck)) return $"{duck.Id} was already discovered.";
        catalog.RefreshOverriddenProgress(equipmentChanged: false);
        return $"Discovered {duck.Id}.";
    }

    private static string DuckOwnership(string id, bool purchased)
    {
        var catalog = DuckCatalog.Load();
        if (catalog == null) return "Error: The duck catalog is unavailable.";
        string state = purchased ? "discovered and purchased" : "undiscovered";
        if (Matches(id, "all"))
        {
            int count = catalog.OverrideOwnership(Ducks(catalog), purchased);
            return $"{count} duck(s) changed to {state}.";
        }
        var duck = Ducks(catalog).FirstOrDefault(entry => Matches(entry.Id, id));
        if (duck == null) return $"Error: Unknown duck '{id}'. Use duck list.";
        catalog.OverrideOwnership(new[] { duck }, purchased);
        return $"{duck.Id} is {state}.";
    }

    private static string DuckEquipment(string id, bool equipped)
    {
        var catalog = DuckCatalog.Load();
        if (catalog == null) return "Error: The duck catalog is unavailable.";
        var duck = Ducks(catalog).FirstOrDefault(entry => Matches(entry.Id, id));
        if (duck == null) return $"Error: Unknown duck '{id}'. Use duck list.";
        if (!duck.Purchased) return $"Error: {duck.Id} must be purchased first.";
        if (duck.Ability == null) return $"Error: {duck.Id} has no equippable ability.";
        if (duck.Enabled != equipped)
        {
            catalog.TrySetEnabled(duck.Id, equipped);
            catalog.RefreshOverriddenProgress(equipmentChanged: false);
        }
        return $"{duck.Id} is {(equipped ? "equipped" : "unequipped")}.";
    }

    private static string DiscoverFrogs(string argument)
    {
        if (!Matches(argument, "all")) return "Error: Usage: frog discover all";
        var catalog = ProgressCatalog.Load();
        if (catalog == null || catalog.Frogs == null || catalog.Frogs.Length == 0)
            return "Error: The frog catalog is unavailable.";
        return $"Discovered {GameSession.DiscoverFrogCollection(catalog.Frogs)} new frog size/variety entries.";
    }

    private static string SetTime(string input, bool add)
    {
        if (!TryAmount(input, out int seconds)) return "Error: Enter a non-negative whole number of seconds.";
        var session = GameSession.instance;
        if (session == null || !session.CanEditRunTimer) return "Error: An active run is required.";
        double remaining = add ? (double)session.CurrentRun.remainingTime + seconds : seconds;
        // The HUD rounds float seconds into a signed int.
        if (remaining > 2147483520d) return "Error: The remaining time would exceed the timer limit.";
        session.SetRunTime((float)remaining);
        return $"Remaining run time: {session.CurrentRun.remainingTime:0.##} seconds.";
    }

    private static string FreezeTime()
    {
        var session = GameSession.instance;
        if (session == null || !session.CanEditRunTimer) return "Error: An active run is required.";
        return session.ToggleRunTimer() ? "Round timer frozen." : "Round timer resumed.";
    }
}
