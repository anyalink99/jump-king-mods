using System;
using System.Collections.Generic;

namespace JKRuntime.UI
{
    public sealed class UiRegistrationScope : IDisposable
    {
        private readonly string ownerId;
        private readonly List<IDisposable> leases = new List<IDisposable>();
        private bool disposed, closing, releasing;

        public UiRegistrationScope(string owner)
        {
            if (string.IsNullOrWhiteSpace(owner)) throw new ArgumentException("Owner id is required", "owner");
            ownerId = owner.Trim();
        }

        public string OwnerId { get { return ownerId; } }

        public void RegisterBinding(UiBindingDefinition definition) { Add(delegate { return UIApi.RegisterBinding(definition); }); }
        public void RegisterInteraction(WorldInteraction definition) { Add(delegate { return UIApi.RegisterInteraction(definition); }); }
        public void RegisterInputAction(UiInputActionDefinition definition) { Add(delegate { return UIApi.RegisterInputAction(definition); }); }
        public void RegisterDebugAction(UiDebugActionDefinition definition) { Add(delegate { return UIApi.RegisterDebugAction(definition); }); }
        public void RegisterCurrency(UiCurrencyDefinition definition) { Add(delegate { return UIApi.RegisterCurrency(definition); }); }
        public void RegisterMerchantOffer(MerchantOfferDefinition definition) { Add(delegate { return UIApi.RegisterMerchantOffer(definition); }); }
        public void RegisterMerchant(MerchantDefinition definition) { Add(delegate { return UIApi.RegisterMerchant(definition); }); }
        public void RegisterInventoryItem(UiInventoryItemDefinition definition) { Add(delegate { return UIApi.RegisterInventoryItem(definition); }); }
        public void RegisterMainMenuItem(UiMainMenuItemDefinition definition) { Add(delegate { return UIApi.RegisterMainMenuItem(definition); }); }
        public void RegisterPauseMenuItem(UiPauseMenuItemDefinition definition) { Add(delegate { return UIApi.RegisterPauseMenuItem(definition); }); }
        public void RegisterModSettingLabel(string settingId, string label) { Add(delegate { return UIApi.RegisterModSettingLabel(settingId, label); }); }

        private void Add(Func<IDisposable> register)
        {
            if (closing) throw new ObjectDisposedException("UiRegistrationScope");
            leases.Add(register());
        }

        public void Dispose()
        {
            if (disposed) return;
            if (releasing) throw new InvalidOperationException("Reentrant UI registration cleanup");
            closing = releasing = true;
            var errors = new List<Exception>();
            try
            {
                for (int i = leases.Count - 1; i >= 0; i--)
                {
                    try { leases[i].Dispose(); leases.RemoveAt(i); }
                    catch (Exception error) { errors.Add(error); }
                }
            }
            finally { releasing = false; }
            if (errors.Count != 0) throw new AggregateException("UI registration cleanup incomplete: " + ownerId, errors);
            disposed = true;
        }
    }
}
