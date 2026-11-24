using System;
using System.Collections.Generic;

namespace FeiYu.Shop
{
    public enum Goods { Water, Flour, Sugar, Cookies, Oven, Box, Jar, JarSet }
    public enum Supplier { Wholesale, Ingredients, Equipment, Online }

    [Serializable]
    public sealed class Parcel
    {
        public Goods goods;
        public int quantity;
        public int width;
        public int height;
        public bool boxed;
        public Carrying contents;
    }

    [Serializable]
    public sealed class BagSlot
    {
        public Parcel parcel;
        public int x;
        public int y;
        public bool rotated;
        public int Width => rotated ? parcel.height : parcel.width;
        public int Height => rotated ? parcel.width : parcel.height;
    }

    [Serializable]
    public sealed class Carrying
    {
        public const int Width = 6;
        public const int Height = 4;
        public int columns = Width;
        public List<BagSlot> bag = new();
        private Parcel legacyHand;

        // Older saves contain this field. New saves only serialize the bag.
        public Parcel hand { set => legacyHand = value; }

        internal Parcel RecoverLegacyParcel()
        {
            Parcel parcel = legacyHand;
            legacyHand = null;
            return TryBag(parcel) ? null : parcel;
        }

        public bool TryBag(Parcel parcel)
        {
            if (parcel == null)
                return false;

            var slot = new BagSlot { parcel = parcel };
            int orientations = parcel.width == parcel.height ? 1 : 2;
            for (int turn = 0; turn < orientations; turn++)
            for (int y = 0; y < Height; y++)
            for (int x = 0; x < columns; x++)
            {
                bool rotated = turn != 0;
                if (!Fits(slot, x, y, rotated))
                    continue;

                slot.x = x;
                slot.y = y;
                slot.rotated = rotated;
                bag.Add(slot);
                return true;
            }

            return false;
        }

        public bool TryMove(BagSlot slot, int x, int y, bool rotated)
        {
            if (!bag.Contains(slot) || !Fits(slot, x, y, rotated))
                return false;

            slot.x = x;
            slot.y = y;
            slot.rotated = rotated;
            return true;
        }

        public bool Fits(BagSlot slot, int x, int y, bool rotated)
        {
            int width = rotated ? slot.parcel.height : slot.parcel.width;
            int height = rotated ? slot.parcel.width : slot.parcel.height;
            if (x < 0 || y < 0 || x + width > columns || y + height > Height)
                return false;

            foreach (BagSlot other in bag)
            {
                if (other != slot && x < other.x + other.Width && x + width > other.x &&
                    y < other.y + other.Height && y + height > other.y)
                    return false;
            }

            return true;
        }

        internal bool Remove(Parcel parcel) => bag.RemoveAll(slot => slot.parcel == parcel) > 0;
    }

    public enum FixtureKind { Rack, Shelf, Register, Oven }

    [Serializable]
    public sealed class Fixture
    {
        public FixtureKind kind;
        public int x;
        public int y;
        public Carrying storage;
        public int[] stock;
    }
}
