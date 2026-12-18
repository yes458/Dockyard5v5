using System;
using System.Collections.Generic;
using FpsTraining.Loadout;
using UnityEngine;

namespace FpsTraining.Economy
{
    public enum WeaponRequestState
    {
        Pending = 0,
        Reserved = 1,
        Fulfilled = 2,
        Expired = 3,
        Cancelled = 4,
        /// <summary>b19: a poor bot's ask that only the human may
        /// answer, by clicking the team-mate card in the buy menu.
        /// Bot payers never reserve or fulfil it; refunding the
        /// human's purchase reopens it.</summary>
        AwaitHumanPayer = 5
    }

    /// <summary>
    /// One player's ask: "buy me this". Created by the buy menu
    /// (right-click request, UI owned elsewhere), priced from the
    /// catalog at creation so the teammate panel marker and the payer
    /// judgement read the same number, and fulfilled through the
    /// existing TryBuyFor path - payer pays, recipient receives, the
    /// replaced weapon drops at the recipient's feet, refund belongs
    /// to the payer. That inheritance was verified against
    /// LoadoutService.TryBuyFor / TryRefund, not assumed.
    /// </summary>
    public sealed class WeaponRequest
    {
        public int RequesterId;
        public string ItemId = "";
        public int Price;
        public int RoundNumber;
        /// <summary>Buy-phase tick the request was made on.</summary>
        public int CreatedPhaseTick;
        /// <summary>Seeded 1-5 s response delay: the earliest phase
        /// tick a bot may fulfil this, so a request is never answered
        /// on the same frame it appears.</summary>
        public int EarliestFulfilTick;
        public WeaponRequestState State = WeaponRequestState.Pending;
        /// <summary>Bot who reserved the money, -1 while unreserved.
        /// The reservation lock is what stops two bots buying the
        /// same request (or one bot promising the same credits twice).</summary>
        public int ReservedByPayerId = -1;
        /// <summary>Who actually paid, -1 until fulfilled. Refunding
        /// a human-paid AwaitHumanPayer request reopens it; the payer
        /// id is how the refund path knows it was that request.</summary>
        public int FulfilledByPayerId = -1;

        public bool IsOpen
        {
            get
            {
                return State == WeaponRequestState.Pending ||
                       State == WeaponRequestState.Reserved ||
                       State == WeaponRequestState.AwaitHumanPayer;
            }
        }
    }

    /// <summary>What the teammate panel draws for one open request:
    /// who, what, how much. Pure data; the panel itself is UI-owned.</summary>
    public struct RequestMarker
    {
        public int PlayerId;
        public string ItemId;
        public int Price;
        public bool Reserved;
        /// <summary>True when only the human can answer (click the
        /// team-mate card to buy); the panel highlights these.</summary>
        public bool AwaitsHumanPayer;
        /// <summary>Localization key for the marker label.</summary>
        public string LabelKey;
    }

    /// <summary>How a gift physically reaches the recipient. The
    /// shipped execution is EquipDirect (TryBuyFor). The other two
    /// are the judged delivery for a drop-based fulfilment (recipient
    /// already holds a primary they may want to keep): within 6 m a
    /// light toss toward the recipient, beyond that a drop at the
    /// buyer's feet. Executing a toss needs a Loadout drop-creation
    /// API that does not exist yet - see the patch report; the
    /// judgement itself is pinned here and tested.</summary>
    public enum GiftDelivery
    {
        EquipDirect = 0,
        DropAtBuyerFeet = 1,
        TossTowardRecipient = 2
    }

    /// <summary>
    /// Reservation locks for gift money. One recipient can be promised
    /// at most one gift, one payer's promised total can never exceed
    /// the surplus they declared, and a request item can be reserved
    /// once. Release on fulfilment/expiry; a stale lock is a bug the
    /// tests catch, not a state to paper over.
    /// </summary>
    public sealed class GiftReservationBook
    {
        private readonly Dictionary<int, int> _byRecipient =
            new Dictionary<int, int>(); // recipient -> payer
        private readonly Dictionary<int, int> _promisedByPayer =
            new Dictionary<int, int>(); // payer -> credits promised
        private readonly Dictionary<int, int> _surplusByPayer =
            new Dictionary<int, int>();

        public void DeclareSurplus(int payerId, int surplusCredits)
        {
            _surplusByPayer[payerId] = Math.Max(0, surplusCredits);
        }

        public int PromisedBy(int payerId)
        {
            int promised;
            return _promisedByPayer.TryGetValue(payerId, out promised)
                ? promised : 0;
        }

        public bool RecipientReserved(int recipientId)
        {
            return _byRecipient.ContainsKey(recipientId);
        }

        public bool TryReserve(int payerId, int recipientId, int price)
        {
            if (payerId == recipientId || price < 0) return false;
            if (_byRecipient.ContainsKey(recipientId)) return false;
            int surplus;
            if (!_surplusByPayer.TryGetValue(payerId, out surplus))
                return false;
            if (PromisedBy(payerId) + price > surplus) return false;
            _byRecipient[recipientId] = payerId;
            _promisedByPayer[payerId] = PromisedBy(payerId) + price;
            return true;
        }

        public void Release(int recipientId, int price)
        {
            int payer;
            if (!_byRecipient.TryGetValue(recipientId, out payer)) return;
            _byRecipient.Remove(recipientId);
            _promisedByPayer[payer] =
                Math.Max(0, PromisedBy(payer) - Math.Max(0, price));
        }

        public void Clear()
        {
            _byRecipient.Clear();
            _promisedByPayer.Clear();
            _surplusByPayer.Clear();
        }
    }

    /// <summary>One planned gift: who pays, who receives, what, and
    /// the seeded delay before it lands.</summary>
    public sealed class GiftDecision
    {
        public int PayerId;
        public int RecipientId;
        public string ItemId = "";
        public int Price;
        public float DelaySeconds;
        public GiftDelivery Delivery = GiftDelivery.EquipDirect;
        /// <summary>The request this fulfils, or null for a volunteered
        /// gift (the planner's own idea).</summary>
        public WeaponRequest Request;
    }

    /// <summary>
    /// Bot gift purchasing and player-request fulfilment, pure logic.
    /// The rule in one line: surplus = credits - own planned spend -
    /// reserve, and only surplus may be gifted. Since b19 every
    /// strategy except Pistol may gift (the reserve still protects
    /// the payer on Eco/Force), volunteered recipients are bots only
    /// (the human asks by right-click request, or is asked by a poor
    /// bot through AwaitHumanPayer), ranked worst equipment first,
    /// then poorest. Delays are seeded (1-8 s volunteered, 1-5 s
    /// request response) so a match replays identically and five
    /// bots never buy on one frame.
    /// </summary>
    public static class GiftPlanner
    {
        public static bool StrategyMayGift(BuyStrategy strategy)
        {
            // b19:除手枪局外都可送; the reserve gate, not the
            // strategy name, decides whether a payer can afford it.
            return strategy != BuyStrategy.Pistol;
        }

        /// <summary>Credits a payer may gift without breaking their own
        /// plan or next round: purse minus own planned spend minus the
        /// reserve they must keep. Negative answers 0.</summary>
        public static int Surplus(int credits, int ownPlannedSpend,
            int reserveCredits)
        {
            return Math.Max(0, credits - Math.Max(0, ownPlannedSpend) -
                            Math.Max(0, reserveCredits));
        }

        /// <summary>Best gift the surplus reaches. A requested item is
        /// bought as asked or not at all (never silently downgraded);
        /// a volunteered gift is a rifle or nothing (the SMG/heavy/
        /// budget-sniper ladder left with the six removed primaries).
        /// Null when the surplus cannot reach a rifle.</summary>
        public static string ChooseGiftItem(BuyCatalog catalog,
            int surplusCredits, string requestedItemId,
            MatchRandom rng, BotBuyConfig buy)
        {
            if (catalog == null) return null;
            if (!string.IsNullOrEmpty(requestedItemId))
            {
                BuyCatalog.Entry asked = catalog.Find(requestedItemId);
                return asked != null && asked.InShop &&
                       asked.Price <= surplusCredits
                    ? requestedItemId : null;
            }
            string rifle = rng != null && buy != null &&
                           rng.Chance(buy.VandalPreferencePercent)
                ? ItemIds.Vandal : ItemIds.Phantom;
            BuyCatalog.Entry entry = catalog.Find(rifle);
            return entry != null && entry.InShop &&
                   entry.Price <= surplusCredits
                ? rifle : null;
        }

        /// <summary>Recipient order: human first, then worst equipment,
        /// then poorest, then roster order for determinism. Returns
        /// indices into the input list; the input is not mutated.</summary>
        public static List<int> RankRecipients(BuyCatalog catalog,
            List<PlayerState> recipients)
        {
            List<int> order = new List<int>();
            if (recipients == null) return order;
            for (int i = 0; i < recipients.Count; i++) order.Add(i);
            order.Sort(delegate(int a, int b)
            {
                PlayerState pa = recipients[a], pb = recipients[b];
                if (pa.IsHuman != pb.IsHuman) return pa.IsHuman ? -1 : 1;
                int sa = PatchV2Items.EquipmentScore(catalog, pa);
                int sb = PatchV2Items.EquipmentScore(catalog, pb);
                if (sa != sb) return sa.CompareTo(sb);
                if (pa.Credits != pb.Credits)
                    return pa.Credits.CompareTo(pb.Credits);
                return pa.RosterIndex.CompareTo(pb.RosterIndex);
            });
            return order;
        }

        /// <summary>Seeded delay in [min, max] seconds, reproducible
        /// from the stream the caller hands in.</summary>
        public static float SeededDelaySeconds(MatchRandom rng,
            float minSeconds, float maxSeconds)
        {
            float lo = Math.Max(0f, Math.Min(minSeconds, maxSeconds));
            float hi = Math.Max(lo, Math.Max(minSeconds, maxSeconds));
            if (rng == null) return lo;
            int loMs = Mathf.RoundToInt(lo * 1000f);
            int hiMs = Mathf.RoundToInt(hi * 1000f);
            if (hiMs <= loMs) return lo;
            return rng.NextInt(loMs, hiMs + 1) / 1000f;
        }

        /// <summary>Delivery judgement (see GiftDelivery). Direct
        /// equip when the recipient has no primary to lose; a physical
        /// drop otherwise, tossed when close enough to reach.</summary>
        public static GiftDelivery DecideDelivery(float distanceMeters,
            bool recipientHasPrimary)
        {
            if (!recipientHasPrimary) return GiftDelivery.EquipDirect;
            return distanceMeters <= 6f
                ? GiftDelivery.TossTowardRecipient
                : GiftDelivery.DropAtBuyerFeet;
        }

        /// <summary>Initial velocity for the light toss: flat toward
        /// the recipient with a small arc, scaled by distance and
        /// capped so a 6 m toss is a lob, not a throw. Pure; the
        /// physics body that would consume it is Runtime-owned.</summary>
        public static Vector3 TossVelocity(Vector3 from, Vector3 to)
        {
            Vector3 flat = to - from;
            flat.y = 0f;
            float distance = flat.magnitude;
            if (distance < 0.001f) return new Vector3(0f, 1.5f, 0f);
            float speed = Mathf.Clamp(distance * 0.9f, 1.5f, 5.5f);
            Vector3 velocity = flat / distance * speed;
            velocity.y = 2.2f;
            return velocity;
        }

        /// <summary>Panel markers for the open requests of one team.
        /// The caller passes its roster ids; requests from anyone else
        /// (the other team, a stale round) never render.</summary>
        public static List<RequestMarker> MarkersFor(
            List<WeaponRequest> requests, HashSet<int> teamPlayerIds)
        {
            List<RequestMarker> markers = new List<RequestMarker>();
            if (requests == null || teamPlayerIds == null) return markers;
            for (int i = 0; i < requests.Count; i++)
            {
                WeaponRequest r = requests[i];
                if (r == null || !r.IsOpen) continue;
                if (!teamPlayerIds.Contains(r.RequesterId)) continue;
                markers.Add(new RequestMarker
                {
                    PlayerId = r.RequesterId,
                    ItemId = r.ItemId,
                    Price = r.Price,
                    Reserved = r.State == WeaponRequestState.Reserved,
                    AwaitsHumanPayer = r.State ==
                        WeaponRequestState.AwaitHumanPayer,
                    LabelKey = r.State ==
                        WeaponRequestState.AwaitHumanPayer
                        ? "buy.request_click_help"
                        : r.State == WeaponRequestState.Reserved
                            ? "buy.request_reserved" : "buy.requested"
                });
            }
            return markers;
        }
    }
}
