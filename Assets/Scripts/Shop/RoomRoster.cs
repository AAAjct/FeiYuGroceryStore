using System;
using System.Collections.Generic;

namespace FeiYu.Shop
{
    public sealed class RoomRoster
    {
        public const int Capacity = 16;
        private readonly HashSet<string> arrivals;
        private readonly HashSet<string> roles = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> controlled = new(StringComparer.Ordinal);
        private readonly HashSet<string> votes = new(StringComparer.Ordinal);

        public RoomRoster(IEnumerable<string> knownAccounts, IEnumerable<string> existingRoles)
        {
            arrivals = new HashSet<string>(knownAccounts, StringComparer.Ordinal);
            roles.UnionWith(existingRoles);
        }

        public IEnumerable<string> KnownAccounts => arrivals;
        public int OnlineCount => controlled.Count;
        public bool HasMajority => votes.Count > controlled.Count / 2;

        public bool IsClaimed(string actorId) => roles.Contains(actorId) && controlled.ContainsValue(actorId);

        // Only the authenticated host accepts joins and assigns actor IDs.
        public bool Join(string accountId, out bool firstVisit)
        {
            firstVisit = false;
            if (string.IsNullOrWhiteSpace(accountId) || controlled.Count >= Capacity ||
                !controlled.TryAdd(accountId, null))
                return false;

            firstVisit = arrivals.Add(accountId);
            return true;
        }

        public bool AddRole(string actorId) => !string.IsNullOrWhiteSpace(actorId) && roles.Add(actorId);

        public bool Claim(string accountId, string actorId)
        {
            if (!controlled.TryGetValue(accountId, out string current) || !roles.Contains(actorId))
                return false;
            if (current == actorId)
                return true;
            if (controlled.ContainsValue(actorId))
                return false;

            controlled[accountId] = actorId;
            return true;
        }

        public bool Release(string accountId)
        {
            if (!controlled.ContainsKey(accountId))
                return false;
            controlled[accountId] = null;
            return true;
        }

        public bool Leave(string accountId)
        {
            votes.Remove(accountId);
            return controlled.Remove(accountId);
        }

        public bool Vote(string accountId, bool yes)
        {
            if (!controlled.ContainsKey(accountId))
                return false;
            if (yes)
                votes.Add(accountId);
            else
                votes.Remove(accountId);
            return true;
        }

        public void ResetVotes() => votes.Clear();
    }
}
