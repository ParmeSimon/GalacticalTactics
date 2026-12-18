using System;
using System.Linq;
using GalacticTactics.Core;
using UnityEngine;
using UnityEngine.Purchasing;

namespace GalacticTactics
{
    /// <summary>
    /// Vente des packs de Cristaux et du pack de bienvenue par Unity IAP (App Store sur iPhone, boutique simulée dans l'éditeur).
    /// Les produits (Cosmetics.Packs et ShopOffers.WelcomeProductId) doivent exister, en consommables, dans App Store Connect.
    /// </summary>
    public class CrystalStore : MonoBehaviour
    {
        public static CrystalStore Instance { get; private set; }

        /// <summary>Prix chargés, achat crédité ou échoué : l'écran de la boutique se met à jour.</summary>
        public event Action Changed;

        PurchasingController controller;
        string store;

        public bool Ready { get; private set; }

        public static void Create()
        {
            if (Instance != null) return;
            var go = new GameObject("CrystalStore");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<CrystalStore>();
        }

        async void Start()
        {
            try
            {
                store = UnityIAPServices.GetDefaultStore();
                controller = new PurchasingController(store);
                controller.OnStoreDisconnected += (_, d) => Debug.LogWarning($"Boutique déconnectée : {d.message}");
                controller.OnProductsFetched += (_, _) =>
                {
                    Ready = true;
                    controller.FetchPurchases(store);
                    Changed?.Invoke();
                };
                controller.OnProductsFetchFailed += (_, f) => Debug.LogWarning($"Produits indisponibles : {f.FailureReason}");
                controller.OnPurchasePending += OnPurchasePending;
                controller.OnPurchaseFailed += (_, o) =>
                {
                    Debug.LogWarning($"Achat échoué : {o.FailureReason}");
                    Changed?.Invoke();
                };
                await controller.Connect();
                var products = Cosmetics.Packs.Select(p => new ProductDefinition(p.ProductId, ProductType.Consumable)).ToList();
                products.Add(new ProductDefinition(ShopOffers.WelcomeProductId, ProductType.Consumable));
                controller.FetchProductsWithNoRetries(products, store);
            }
            catch (Exception e)
            {
                Debug.LogError($"Achats intégrés indisponibles : {e.Message}");
            }
        }

        /// <summary>Prix affiché par la boutique, dans la monnaie du joueur (null tant qu'il n'est pas connu).</summary>
        public string Price(CrystalPack pack) => Price(pack.ProductId);

        public string Price(string productId) => controller?.GetProductById(productId, store)?.metadata.localizedPriceString;

        public void Buy(CrystalPack pack) => Buy(pack.ProductId);

        public void Buy(string productId)
        {
            var product = controller?.GetProductById(productId, store);
            if (product != null) controller.PurchaseProduct(product);
        }

        void OnPurchasePending(string storeName, PendingOrder order)
        {
            foreach (var item in order.CartOrdered.Items())
                Profile.Data.Credit(item.Product.definition.id, order.Info.TransactionID);
            Profile.Save();
            controller.ConfirmPurchase(order);
            Changed?.Invoke();
        }
    }
}
