using System;
using System.Linq;
using FeiYu.Shop;

namespace FeiYu
{
    public sealed partial class TownShop
    {
        private enum TailPage { Receive, Workshop, Dispatch, Accounts }
        private TailPage tailPage;

        private void ShowTailPage(TailPage page, string notice = null)
        {
            tailPage = page;
            Show(Counter.Phone, notice);
            ui.ScrollToTop();
        }

        private void DrawTailWarehouse()
        {
            ui.TailBanner($"第 {Ledger.day} 天   ·   仓位 {Ledger.TailUsed}/{ShopLedger.TailCapacity}");
            int untilMarket = (3 - Ledger.day % 3) % 3;
            ui.Line(Ledger.TailMarketDay ? "今天是市集日，批发商提高收购价。" : $"距下次市集还有 {untilMarket} 天。");

            ui.TailTabs((int)tailPage, index => ShowTailPage((TailPage)index));
            switch (tailPage)
            {
                case TailPage.Receive: DrawTailOffer(); break;
                case TailPage.Workshop: DrawTailWorkshop(); break;
                case TailPage.Dispatch: DrawTailDispatch(); break;
                case TailPage.Accounts: DrawTailAccounts(); break;
            }
        }

        private void DrawTailOffer()
        {
            TailOffer offer = Ledger.CurrentTailOffer;
            ui.Section("整批收货");
            ui.Line($"{offer.Source}   ·   整批 ¥{offer.Cost}");
            ui.Line($"完整罐 {offer.Jars}  /  缺盖罐 {offer.MissingLids}  /  礼盒 {offer.Cartons}");
            string offerAction = Ledger.tailOfferDay == Ledger.day ? "本日报价已接收"
                : Ledger.TailUsed + offer.Space > ShopLedger.TailCapacity ? "仓位不足"
                : Ledger.cash < offer.Cost ? "现金不足" : $"收下整批   ¥{offer.Cost}";
            ui.Action(offerAction, () =>
            {
                if (!Ledger.AcceptTail())
                    return;
                Save();
                ShowTailPage(TailPage.Workshop, "整批到货，请先分拣。");
            }, Ledger.CanAcceptTail);
        }

        private void DrawTailWorkshop()
        {
            ui.Section("分拣与加工");
            if (Ledger.TailUnsorted > 0)
                ui.Action($"分拣到货   {Ledger.TailUnsorted} 件", () => Perform(Ledger.SortTail));
            ui.Line($"缺盖罐 {Ledger.tailMissing} 件   ·   空礼盒 {Ledger.tailCartons} 件");
            if (Ledger.TailWorkReady)
                ui.Action($"打包完成   ·   收取 {Ledger.tailWorkQuantity} 盒", () => Perform(Ledger.CollectTailWork));
            else if (Ledger.tailWorkAt > 0)
                ui.Action($"果酱礼盒制作中   ·   {Ledger.tailWorkQuantity} 盒", null, false);
            else
            {
                ui.Line("缺盖罐 ×2 + 空礼盒 ×1 + ¥5 配料");
                int quantity = Ledger.TailCraftLimit;
                ui.TailActions(
                    ("制作 1 盒 · 8 秒", () => Perform(() => Ledger.StartTailWork()), quantity > 0),
                    (quantity > 1 ? $"制作 {quantity} 盒 · {quantity * ShopLedger.TailWorkSeconds} 秒" : "批量制作",
                        () => Perform(() => Ledger.StartTailWork(quantity)), quantity > 1));
            }

            if (Ledger.tailJars + Ledger.tailSets > 0)
                ui.Action("查看可出货商品", () => ShowTailPage(TailPage.Dispatch));
        }

        private void DrawTailDispatch()
        {
            ui.Section("零售与批发");
            ui.Line($"批发商今日还能收 {Ledger.TailWholesaleRemaining} 件");
            Fixture shelf = Ledger.fixtures.FirstOrDefault(piece => piece.kind == FixtureKind.Shelf &&
                navigation.CanReach(active.Position, ServicePoint(piece)));
            if (shelf != null && Ledger.CarriedProducts().Any(entry => entry.item.goods is Goods.Jar or Goods.JarSet))
                ui.Action("带货前往商品货架", () =>
                {
                    ClosePanel();
                    Approach(Target(shelf), false);
                });
            else
                ui.Line("零售请取货到背包，再到商品货架上架。");

            DrawTailProduct(Goods.Jar);
            DrawTailProduct(Goods.JarSet);
            if (Ledger.tailMissing + Ledger.tailCartons > 0)
                ui.Action($"回收全部散件   +¥{Ledger.tailMissing + Ledger.tailCartons}", () => Perform(Ledger.RecycleTailSupplies));
        }

        private void DrawTailAccounts()
        {
            DrawTailCashFlow("今日尾货收支", Ledger.tailRetailToday, Ledger.tailWholesaleToday, Ledger.tailCostToday);
            if (Ledger.lastReportDay > 0)
                DrawTailCashFlow($"第 {Ledger.lastReportDay} 天尾货收支", Ledger.tailRetailYesterday,
                    Ledger.tailWholesaleYesterday, Ledger.tailCostYesterday);
        }

        private void DrawTailProduct(Goods goods)
        {
            int available = Ledger.TailAvailable(goods);
            int wholesale = Math.Min(available, Ledger.TailWholesaleRemaining);
            int quantity = Math.Min(available, 4);
            ui.ProductRow(new Parcel { goods = goods, quantity = 1, width = 1, height = 1 },
                $"{ShopLedger.Name(goods)}   ·   在库 {available} 件");
            if (available == 0)
                return;

            ui.TailActions(
                ($"取 1 件", () => Take(1), true),
                ("取最多 4 件", () => Take(quantity), quantity > 1),
                ($"批发 1 件 ¥{Ledger.TailWholesalePrice(goods)}",
                    () => Perform(() => Ledger.SellTailWholesale(goods, 1)), wholesale > 0));

            if (wholesale > 1)
                ui.Action($"批发 {wholesale} 件   +¥{wholesale * Ledger.TailWholesalePrice(goods)}",
                    () => Perform(() => Ledger.SellTailWholesale(goods, wholesale)));

            void Take(int amount)
            {
                if (Ledger.TakeTail(goods, amount))
                {
                    Save();
                    Show(Counter.Phone, $"已取 {amount} 件{ShopLedger.Name(goods)}到背包。");
                }
                else
                    Show(Counter.Phone, "背包空间不足，可以少取一些。");
            }
        }

        private void DrawTailCashFlow(string caption, int retail, int wholesale, int cost)
        {
            ui.Section(caption);
            ui.Line($"零售 ¥{retail}   ·   批发与回收 ¥{wholesale}");
            ui.Line($"采购与加工 ¥{cost}   ·   净现金 {retail + wholesale - cost:+0;-0;0} 元");
        }
    }
}
