using System;
using System.Collections.Generic;
using System.IO;
using PirateRoyale.Core;
using PirateRoyale.Data;
using UnityEngine;

namespace PirateRoyale.Services
{
    [Serializable]
    public class QuestData
    {
        public string id, label;
        public int cur, req, reward;
        public bool claimed;
    }

    public class ProfileData
    {
        public int Level = 1, Xp = 0, Trophies = 1200, Gold = 1500, Gems = 200;
        public int ShipsSunkTotal = 0;
        public long LastDailyChestUnix = 0;
        public long QuestResetUnix = 0;
        public List<string> Deck = new List<string>(CardDatabase.DefaultDeck);
        public Dictionary<string, int> Levels = new Dictionary<string, int>();
        public List<string> Chests = new List<string> { "wooden", "golden", null, null };
        public List<QuestData> Quests = new List<QuestData>
        {
            new QuestData { id = "wins", label = "Win 2 Battles", cur = 0, req = 2, reward = 250, claimed = false },
            new QuestData { id = "deploy", label = "Deploy 20 Cards", cur = 0, req = 20, reward = 180, claimed = false }
        };

        public static ProfileData CreateDefault()
        {
            var p = new ProfileData();
            foreach (var c in CardDatabase.All) p.Levels[c.Id] = 1;
            return p;
        }
        public int CardLevel(string id) => Levels.TryGetValue(id, out var v) ? v : 1;
    }

    public struct MatchReward
    {
        public int TrophyDelta, Gold, XpGained;
        public bool Won, LeveledUp;
    }

    public struct ChestReward
    {
        public string Kind, CardId;
        public int Gold, Gems, NewCardLevel;
    }

    /// <summary>JSON save in persistentDataPath (or an explicit path for tests) + meta-game rules ported from the HTML.</summary>
    public class ProfileService
    {
        public ProfileData Profile { get; private set; }
        public string SavePath { get; }
        public BalanceData Balance { get; }
        public Func<long> UnixNow = () => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        public ProfileService(string path = null, BalanceData balance = null)
        {
            SavePath = path ?? Path.Combine(Application.persistentDataPath, "pirate_royale_save.json");
            Balance = balance ?? BalanceData.Default;
            Profile = Load();
            MaybeResetQuests();
        }

        [Serializable]
        private class Dto
        {
            public int level, xp, trophies, gold, gems, shipsSunkTotal;
            public long lastDailyChestUnix, questResetUnix;
            public string[] deck, chests, levelIds;
            public int[] levelValues;
            public QuestData[] quests;
        }

        private ProfileData Load()
        {
            try
            {
                if (File.Exists(SavePath))
                {
                    var dto = JsonUtility.FromJson<Dto>(File.ReadAllText(SavePath));
                    if (dto != null)
                    {
                        var p = ProfileData.CreateDefault();
                        p.Level = dto.level > 0 ? dto.level : 1;
                        p.Xp = dto.xp; p.Trophies = dto.trophies; p.Gold = dto.gold; p.Gems = dto.gems;
                        p.ShipsSunkTotal = dto.shipsSunkTotal;
                        p.LastDailyChestUnix = dto.lastDailyChestUnix; p.QuestResetUnix = dto.questResetUnix;
                        if (dto.deck != null && dto.deck.Length == 8) p.Deck = new List<string>(dto.deck);
                        // Roster removal migration: drop unknown/duplicate
                        // ids from a saved deck and refill from the default
                        // deck so old saves never carry dead hand cards.
                        {
                            var clean = new List<string>();
                            foreach (var id in p.Deck)
                                if (CardDatabase.Has(id) && !clean.Contains(id)) clean.Add(id);
                            foreach (var id in CardDatabase.DefaultDeck)
                            {
                                if (clean.Count >= 8) break;
                                if (!clean.Contains(id)) clean.Add(id);
                            }
                            p.Deck = clean;
                        }
                        if (dto.chests != null && dto.chests.Length == 4) p.Chests = new List<string>(dto.chests);
                        if (dto.levelIds != null && dto.levelValues != null)
                            for (int i = 0; i < Math.Min(dto.levelIds.Length, dto.levelValues.Length); i++)
                                if (CardDatabase.Has(dto.levelIds[i])) p.Levels[dto.levelIds[i]] = dto.levelValues[i];
                        if (dto.quests != null && dto.quests.Length > 0) p.Quests = new List<QuestData>(dto.quests);
                        return p;
                    }
                }
            }
            catch (Exception ex) { Debug.LogWarning($"Profile load failed, using default: {ex.Message}"); }
            return ProfileData.CreateDefault();
        }

        public void Save()
        {
            try
            {
                var dto = new Dto
                {
                    level = Profile.Level, xp = Profile.Xp, trophies = Profile.Trophies, gold = Profile.Gold,
                    gems = Profile.Gems, shipsSunkTotal = Profile.ShipsSunkTotal,
                    lastDailyChestUnix = Profile.LastDailyChestUnix, questResetUnix = Profile.QuestResetUnix,
                    deck = Profile.Deck.ToArray(), chests = Profile.Chests.ToArray(),
                    quests = Profile.Quests.ToArray()
                };
                var ids = new List<string>(); var vals = new List<int>();
                foreach (var kv in Profile.Levels) { ids.Add(kv.Key); vals.Add(kv.Value); }
                dto.levelIds = ids.ToArray(); dto.levelValues = vals.ToArray();
                Directory.CreateDirectory(Path.GetDirectoryName(SavePath));
                File.WriteAllText(SavePath, JsonUtility.ToJson(dto));
            }
            catch (Exception ex) { Debug.LogWarning($"Profile save failed: {ex.Message}"); }
        }

        /// <summary>Finished feature: quests reset every 24h (flag-gated).</summary>
        public bool MaybeResetQuests()
        {
            if (!Balance.QuestsReset24h) return false;
            long now = UnixNow();
            if (Profile.QuestResetUnix == 0) { Profile.QuestResetUnix = now; return false; }
            if (now - Profile.QuestResetUnix >= (long)(Balance.QuestResetHours * 3600f))
            {
                foreach (var q in Profile.Quests) { q.cur = 0; q.claimed = false; }
                Profile.QuestResetUnix = now;
                Save();
                return true;
            }
            return false;
        }

        public MatchReward ApplyMatchResult(bool won, int playerCrowns, bool islandMode, int shipsSunkThisMatch, Func<double> rng)
        {
            var p = Profile;
            int delta = won ? 30 : -16;
            int gold = (won ? 220 : 80) + playerCrowns * 40 + (islandMode ? 80 : 0);
            int xpGain = won ? 45 : 20;
            p.Trophies = Math.Max(0, p.Trophies + delta);
            p.Gold += gold;
            p.ShipsSunkTotal += shipsSunkThisMatch;
            p.Xp += xpGain;
            bool leveled = false;
            while (p.Level > 0 && p.Xp >= p.Level * 100) { p.Xp -= p.Level * 100; p.Level++; leveled = true; }
            if (won)
            {
                var wq = p.Quests.Find(q => q.id == "wins");
                if (wq != null && !wq.claimed) wq.cur = Math.Min(wq.req, wq.cur + 1);
                int slot = p.Chests.FindIndex(x => x == null);
                if (slot >= 0)
                {
                    double r = rng != null ? rng() : UnityEngine.Random.value;
                    p.Chests[slot] = r < 0.3 ? "golden" : "wooden";
                }
            }
            Save();
            return new MatchReward { TrophyDelta = delta, Gold = gold, XpGained = xpGain, Won = won, LeveledUp = leveled };
        }

        public void AddDeployQuestProgress()
        {
            var dq = Profile.Quests.Find(q => q.id == "deploy");
            if (dq != null && !dq.claimed) dq.cur = Math.Min(dq.req, dq.cur + 1);
        }

        public ChestReward RewardChest(string kind, Func<double> rng)
        {
            double r = rng != null ? rng() : UnityEngine.Random.value;
            var card = CardDatabase.All[Math.Min(CardDatabase.All.Count - 1, (int)(r * CardDatabase.All.Count))];
            int gold = kind == "golden" ? 420 : 160;
            int gems = kind == "golden" ? 25 : 5;
            Profile.Gold += gold; Profile.Gems += gems;
            int nl = Profile.CardLevel(card.Id) + 1;
            Profile.Levels[card.Id] = nl;
            Save();
            return new ChestReward { Kind = kind, CardId = card.Id, Gold = gold, Gems = gems, NewCardLevel = nl };
        }

        public bool BuyChest(string kind) => BuyChestReward(kind, out _);
        public bool BuyChestReward(string kind, out ChestReward reward)
        {
            reward = default;
            if (kind == "wooden") { if (Profile.Gold < 300) return false; Profile.Gold -= 300; }
            else { if (Profile.Gems < 80) return false; Profile.Gems -= 80; }
            reward = RewardChest(kind, null);
            return true;
        }

        public bool FreeChestReady => UnixNow() - Profile.LastDailyChestUnix >= 6 * 3600;
        public long FreeChestSecondsRemaining => Math.Max(0, 6 * 3600 - (UnixNow() - Profile.LastDailyChestUnix));

        public ChestReward? ClaimFreeGoldenChest()
        {
            if (!FreeChestReady) return null;
            Profile.LastDailyChestUnix = UnixNow();
            return RewardChest("golden", null);
        }

        public bool ClaimQuest(string id)
        {
            var q = Profile.Quests.Find(x => x.id == id);
            if (q == null || q.claimed || q.cur < q.req) return false;
            q.claimed = true; Profile.Gold += q.reward; Save();
            return true;
        }

        public int UpgradeCost(string cardId) => Profile.CardLevel(cardId) * 200;
        public bool UpgradeCard(string cardId)
        {
            int cost = UpgradeCost(cardId);
            if (Profile.Gold < cost || !CardDatabase.Has(cardId)) return false;
            Profile.Gold -= cost;
            Profile.Levels[cardId] = Profile.CardLevel(cardId) + 1;
            Save();
            return true;
        }

        public bool SetDeck(IList<string> ids)
        {
            if (ids == null || ids.Count != 8) return false;
            var seen = new HashSet<string>();
            foreach (var id in ids) { if (!CardDatabase.Has(id) || !seen.Add(id)) return false; }
            Profile.Deck = new List<string>(ids);
            Save();
            return true;
        }

        public ChestReward? OpenChestSlot(int idx)
        {
            if (idx < 0 || idx >= Profile.Chests.Count || Profile.Chests[idx] == null) return null;
            string kind = Profile.Chests[idx];
            Profile.Chests[idx] = null;
            return RewardChest(kind, null);
        }
    }
}
