using System;
using System.Collections.Generic;
using BehaviorTree;
using JumpKing.MiscEntities.WorldItems;
using LanguageJK;
using Microsoft.Xna.Framework;

namespace JKRuntime.UI
{
    public sealed class UiCurrencyDefinition
    {
        public string Id { get; private set; }
        public string Name { get; private set; }
        public string PluralName { get; private set; }
        public int ExchangeUnit { get; private set; }
        public Func<int> GetBalance { get; private set; }
        public Func<int, bool> Spend { get; private set; }
        public Action<int> Grant { get; private set; }
        public Action<Rectangle> DrawIcon { get; private set; }

        public UiCurrencyDefinition(
            string id,
            string name,
            string pluralName,
            int exchangeUnit,
            Func<int> getBalance,
            Func<int, bool> spend,
            Action<int> grant,
            Action<Rectangle> drawIcon)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Currency id is required", "id");
            if (getBalance == null) throw new ArgumentNullException("getBalance");
            if (spend == null) throw new ArgumentNullException("spend");
            if (grant == null) throw new ArgumentNullException("grant");
            if (drawIcon == null) throw new ArgumentNullException("drawIcon");
            Id = id;
            Name = string.IsNullOrWhiteSpace(name) ? id : name;
            PluralName = string.IsNullOrWhiteSpace(pluralName) ? Name + "s" : pluralName;
            ExchangeUnit = Math.Max(1, exchangeUnit);
            GetBalance = getBalance;
            Spend = spend;
            Grant = grant;
            DrawIcon = drawIcon;
        }

        public string GetName(int count) { return count == 1 ? Name : PluralName; }
    }

    public sealed class UiInventoryItemDefinition
    {
        public string Id { get; private set; }
        public string Name { get; private set; }
        public string PluralName { get; private set; }
        public string Description { get; private set; }
        public Color Color { get; private set; }
        public Func<int> GetCount { get; private set; }
        public Func<bool> IsVisible { get; private set; }
        public Func<bool> CanActivate { get; private set; }
        public Func<string> GetActionLabel { get; private set; }
        public Func<bool> Activate { get; private set; }
        public Func<bool> IsEquipped { get; private set; }
        public Func<bool, bool> SetEquipped { get; private set; }
        public bool IsEquipment { get { return SetEquipped != null; } }

        public UiInventoryItemDefinition(
            string id,
            string name,
            string description,
            Color color,
            Func<int> getCount,
            Func<bool> isVisible = null,
            Func<bool> canActivate = null,
            Func<string> getActionLabel = null,
            Func<bool> activate = null,
            string pluralName = null)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("Inventory item id is required", "id");
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("Inventory item name is required", "name");
            if (getCount == null) throw new ArgumentNullException("getCount");
            Id = id.Trim();
            Name = name;
            PluralName = string.IsNullOrWhiteSpace(pluralName) ? name + "s" : pluralName;
            Description = description ?? string.Empty;
            Color = color;
            GetCount = getCount;
            IsVisible = isVisible ?? delegate { return getCount() > 0; };
            CanActivate = canActivate ?? delegate { return activate != null; };
            GetActionLabel = getActionLabel ?? delegate { return "Use"; };
            Activate = activate;
        }

        public static UiInventoryItemDefinition Equipment(
            string id,
            string name,
            string description,
            Color color,
            Func<int> getCount,
            Func<bool> isEquipped,
            Func<bool, bool> setEquipped,
            Func<bool> isVisible = null,
            Func<bool> canEquip = null,
            string pluralName = null)
        {
            if (isEquipped == null) throw new ArgumentNullException("isEquipped");
            if (setEquipped == null) throw new ArgumentNullException("setEquipped");
            UiInventoryItemDefinition definition = new UiInventoryItemDefinition(
                id,
                name,
                description,
                color,
                getCount,
                isVisible,
                canEquip,
                delegate { return language.TOGGLEITEM_EQUIP; },
                null,
                pluralName);
            definition.IsEquipped = isEquipped;
            definition.SetEquipped = setEquipped;
            return definition;
        }
    }

    public sealed class UiCompactGridItemDefinition
    {
        public string Label { get; private set; }
        public string Subtitle { get; private set; }
        public IBTnode Child { get; private set; }
        public Func<bool> IsVisible { get; private set; }

        public UiCompactGridItemDefinition(
            string label,
            IBTnode child,
            string subtitle = null,
            Func<bool> isVisible = null)
        {
            if (string.IsNullOrWhiteSpace(label))
                throw new ArgumentException("Grid item label is required", "label");
            if (child == null) throw new ArgumentNullException("child");
            Label = label;
            Child = child;
            Subtitle = subtitle ?? string.Empty;
            IsVisible = isVisible ?? delegate { return true; };
        }
    }

    public sealed class MerchantOfferDefinition
    {
        public string Id { get; private set; }
        public string Name { get; private set; }
        public string Description { get; private set; }
        public Items Currency { get; private set; }
        public string CurrencyId { get; private set; }
        public int Price { get { return Math.Max(1, GetPrice()); } }
        public Color Color { get; private set; }
        public Func<bool> CanPurchase { get; private set; }
        public Func<bool> IsOwned { get; private set; }
        public Func<int> GetPrice { get; private set; }
        public Action Grant { get; private set; }
        public Action Revoke { get; private set; }
        public Action<Rectangle> DrawIcon { get; private set; }

        public MerchantOfferDefinition(
            string id,
            string name,
            string description,
            Items currency,
            int price,
            Color color,
            Action grant,
            Func<bool> canPurchase = null,
            Action<Rectangle> drawIcon = null)
            : this(id, name, description, UIApi.VanillaCurrencyId(currency), price, color, grant, canPurchase, drawIcon)
        {
            Currency = currency;
        }

        public MerchantOfferDefinition(
            string id,
            string name,
            string description,
            string currencyId,
            int price,
            Color color,
            Action grant,
            Func<bool> canPurchase = null,
            Action<Rectangle> drawIcon = null)
            : this(
                id,
                name,
                description,
                currencyId,
                FixedPrice(price),
                color,
                grant,
                canPurchase,
                null,
                drawIcon)
        {
        }

        public MerchantOfferDefinition(
            string id,
            string name,
            string description,
            string currencyId,
            Func<int> getPrice,
            Color color,
            Action grant,
            Func<bool> canPurchase,
            Func<bool> isOwned,
            Action<Rectangle> drawIcon,
            Action revoke = null)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Offer id is required", "id");
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Offer name is required", "name");
            if (getPrice == null) throw new ArgumentNullException("getPrice");
            if (grant == null) throw new ArgumentNullException("grant");
            if (string.IsNullOrWhiteSpace(currencyId)) throw new ArgumentException("Currency id is required", "currencyId");
            Id = id;
            Name = name;
            Description = description ?? string.Empty;
            Currency = Items.NULL;
            CurrencyId = currencyId;
            GetPrice = getPrice;
            Color = color;
            Grant = grant;
            Revoke = revoke ?? delegate { };
            CanPurchase = canPurchase ?? delegate { return true; };
            IsOwned = isOwned ?? delegate { return false; };
            DrawIcon = drawIcon;
        }

        private static Func<int> FixedPrice(int price)
        {
            if (price <= 0) throw new ArgumentOutOfRangeException("price");
            return delegate { return price; };
        }
    }

    public sealed class MerchantExchangeDefinition
    {
        public string FromCurrencyId { get; private set; }
        public int FromAmount { get; private set; }
        public string ToCurrencyId { get; private set; }
        public int ToAmount { get; private set; }

        public MerchantExchangeDefinition(string fromCurrencyId, int fromAmount, string toCurrencyId, int toAmount)
        {
            if (string.IsNullOrWhiteSpace(fromCurrencyId)) throw new ArgumentException("Source currency is required", "fromCurrencyId");
            if (string.IsNullOrWhiteSpace(toCurrencyId)) throw new ArgumentException("Target currency is required", "toCurrencyId");
            if (fromAmount <= 0) throw new ArgumentOutOfRangeException("fromAmount");
            if (toAmount <= 0) throw new ArgumentOutOfRangeException("toAmount");
            FromCurrencyId = fromCurrencyId;
            FromAmount = fromAmount;
            ToCurrencyId = toCurrencyId;
            ToAmount = toAmount;
        }
    }

    public sealed class MerchantDefinition
    {
        public string Id { get; private set; }
        public string Title { get; private set; }
        public string InteractionLabel { get; private set; }
        public int Priority { get; private set; }
        public Func<bool> IsAvailable { get; private set; }
        public Func<IList<MerchantOfferDefinition>> GetOffers { get; private set; }
        public Func<IList<MerchantExchangeDefinition>> GetExchanges { get; private set; }

        public MerchantDefinition(
            string id,
            string title,
            string interactionLabel,
            int priority,
            Func<bool> isAvailable,
            Func<IList<MerchantOfferDefinition>> getOffers,
            Func<IList<MerchantExchangeDefinition>> getExchanges = null)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Merchant id is required", "id");
            if (isAvailable == null) throw new ArgumentNullException("isAvailable");
            if (getOffers == null) throw new ArgumentNullException("getOffers");
            Id = id;
            Title = string.IsNullOrWhiteSpace(title) ? "Merchant" : title;
            InteractionLabel = string.IsNullOrWhiteSpace(interactionLabel) ? "Trade" : interactionLabel;
            Priority = priority;
            IsAvailable = isAvailable;
            GetOffers = getOffers;
            GetExchanges = getExchanges ?? delegate { return new List<MerchantExchangeDefinition>(); };
        }
    }
}
