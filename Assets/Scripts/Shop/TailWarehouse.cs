using System;

namespace FeiYu.Shop
{
    public readonly struct TailOffer
    {
        public readonly string Source;
        public readonly int Jars;
        public readonly int MissingLids;
        public readonly int Cartons;
        public readonly int Cost;

        public TailOffer(string source, int jars, int missingLids, int cartons, int cost)
        {
            Source = source;
            Jars = jars;
            MissingLids = missingLids;
            Cartons = cartons;
            Cost = cost;
        }

        public int Space => Jars + MissingLids + Cartons;
    }

    public sealed partial class ShopLedger
    {
        public const int TailCapacity = 36;
        public const int TailWorkCost = 5;
        public const int TailWorkSeconds = 8;

        private static readonly TailOffer[] TailOffers =
        {
            new("早餐铺换包装", 6, 4, 4, 58),
            new("纸品店清库", 4, 6, 7, 68),
            new("市集摊主撤档", 10, 3, 2, 80),
            new("社区团购退仓", 3, 8, 5, 71),
            new("果酱工坊停产", 8, 2, 6, 74),
            new("礼品店换季", 5, 8, 4, 91)
        };

        public int tailOfferDay;
        public int tailUnsortedJars;
        public int tailUnsortedMissing;
        public int tailUnsortedCartons;
        public int tailJars;
        public int tailMissing;
        public int tailCartons;
        public int tailSets;
        public double tailWorkAt;
        public int tailWorkQuantity;
        public int tailWholesaleCount;
        public int tailCostToday;
        public int tailRetailToday;
        public int tailWholesaleToday;
        public int tailCostYesterday;
        public int tailRetailYesterday;
        public int tailWholesaleYesterday;

        public static bool IsRetail(Goods goods) => goods is Goods.Water or Goods.Flour or Goods.Sugar
            or Goods.Cookies or Goods.Jar or Goods.JarSet;

        public TailOffer CurrentTailOffer => TailOffers[(day - 1) % TailOffers.Length];
        public bool TailMarketDay => day % 3 == 0;
        public int TailUnsorted => tailUnsortedJars + tailUnsortedMissing + tailUnsortedCartons;
        public int TailUsed => TailUnsorted + tailJars + tailMissing + tailCartons + tailSets + tailWorkQuantity;
        public bool TailWorkReady => tailWorkAt > 0 && time >= tailWorkAt;
        public int TailWholesaleRemaining => Math.Max(0, (TailMarketDay ? 8 : 4) - tailWholesaleCount);
        public bool CanAcceptTail => tailOfferDay != day && TailUsed + CurrentTailOffer.Space <= TailCapacity
            && cash >= CurrentTailOffer.Cost;

        public bool AcceptTail()
        {
            if (!CanAcceptTail)
                return false;

            TailOffer offer = CurrentTailOffer;
            tailOfferDay = day;
            cash -= offer.Cost;
            tailCostToday += offer.Cost;
            tailUnsortedJars += offer.Jars;
            tailUnsortedMissing += offer.MissingLids;
            tailUnsortedCartons += offer.Cartons;
            return true;
        }

        public bool SortTail()
        {
            if (TailUnsorted == 0)
                return false;

            tailJars += tailUnsortedJars;
            tailMissing += tailUnsortedMissing;
            tailCartons += tailUnsortedCartons;
            tailUnsortedJars = tailUnsortedMissing = tailUnsortedCartons = 0;
            return true;
        }

        public int TailCraftLimit => tailWorkAt > 0 ? 0 :
            Math.Min(4, Math.Min(tailMissing / 2, Math.Min(tailCartons, cash / TailWorkCost)));

        public bool StartTailWork(int quantity = 1)
        {
            if (quantity < 1 || quantity > TailCraftLimit)
                return false;

            int cost = TailWorkCost * quantity;
            cash -= cost;
            tailCostToday += cost;
            tailMissing -= 2 * quantity;
            tailCartons -= quantity;
            tailWorkQuantity = quantity;
            tailWorkAt = time + TailWorkSeconds * quantity;
            return true;
        }

        public bool CollectTailWork()
        {
            if (!TailWorkReady)
                return false;

            tailWorkAt = 0;
            tailSets += tailWorkQuantity;
            tailWorkQuantity = 0;
            return true;
        }

        public int TailAvailable(Goods goods) => goods switch
        {
            Goods.Jar => tailJars,
            Goods.JarSet => tailSets,
            _ => 0
        };

        public bool TakeTail(Goods goods, int quantity)
        {
            if (quantity < 1 || quantity > 4 || quantity > TailAvailable(goods) || !Take(Loose(goods, quantity)))
                return false;
            RemoveTail(goods, quantity);
            return true;
        }

        public int TailWholesalePrice(Goods goods) => goods switch
        {
            Goods.Jar => TailMarketDay ? 12 : 8,
            Goods.JarSet => TailMarketDay ? 27 : 19,
            _ => 0
        };

        public bool SellTailWholesale(Goods goods, int quantity)
        {
            if (quantity < 1 || quantity > TailAvailable(goods) || quantity > TailWholesaleRemaining)
                return false;
            int amount = TailWholesalePrice(goods) * quantity;
            RemoveTail(goods, quantity);
            tailWholesaleCount += quantity;
            cash += amount;
            tailWholesaleToday += amount;
            return true;
        }

        public bool RecycleTailSupplies()
        {
            int amount = tailMissing + tailCartons;
            if (amount == 0)
                return false;

            tailMissing = tailCartons = 0;
            cash += amount;
            tailWholesaleToday += amount;
            return true;
        }

        private void RemoveTail(Goods goods, int quantity)
        {
            if (goods == Goods.Jar)
                tailJars -= quantity;
            else
                tailSets -= quantity;
        }

        private void FinishTailDay()
        {
            tailCostYesterday = tailCostToday;
            tailRetailYesterday = tailRetailToday;
            tailWholesaleYesterday = tailWholesaleToday;
            tailCostToday = tailRetailToday = tailWholesaleToday = tailWholesaleCount = 0;
        }
    }
}
