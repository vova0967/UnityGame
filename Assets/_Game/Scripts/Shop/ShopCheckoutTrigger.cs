using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Trigger-зона кассы.
///
/// Учитывает несколько Collider одного товара как один ShopProduct.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Collider))]
public sealed class ShopCheckoutTrigger : MonoBehaviour
{
    [SerializeField]
    private ShopCheckout checkout;

    private readonly Dictionary<
        ShopProduct,
        HashSet<Collider>>
        contacts =
            new Dictionary<
                ShopProduct,
                HashSet<Collider>>();

    private Collider triggerCollider;

    private void Awake()
    {
        triggerCollider =
            GetComponent<Collider>();

        if (triggerCollider != null)
        {
            triggerCollider.isTrigger =
                true;
        }

        ResolveCheckout();
    }

    private void OnDisable()
    {
        ClearContacts();
    }

    private void OnTriggerEnter(
        Collider other)
    {
        if (other == null)
        {
            return;
        }

        ResolveCheckout();

        if (checkout == null)
        {
            return;
        }

        ShopProduct product =
            other.GetComponentInParent<
                ShopProduct>();

        if (product == null)
        {
            return;
        }

        if (!contacts.TryGetValue(
                product,
                out HashSet<Collider> colliders))
        {
            colliders =
                new HashSet<Collider>();

            contacts.Add(
                product,
                colliders);
        }

        bool wasEmpty =
            colliders.Count == 0;

        colliders.Add(
            other);

        if (wasEmpty &&
            colliders.Count > 0)
        {
            checkout.RegisterProduct(
                product);
        }
    }

    private void OnTriggerExit(
        Collider other)
    {
        if (other == null)
        {
            return;
        }

        ShopProduct product =
            other.GetComponentInParent<
                ShopProduct>();

        if (product == null ||
            !contacts.TryGetValue(
                product,
                out HashSet<Collider> colliders))
        {
            return;
        }

        colliders.Remove(
            other);

        if (colliders.Count > 0)
        {
            return;
        }

        contacts.Remove(
            product);

        if (checkout != null)
        {
            checkout.UnregisterProduct(
                product);
        }
    }

    private void ClearContacts()
    {
        if (checkout != null)
        {
            foreach (
                ShopProduct product
                in contacts.Keys)
            {
                if (product != null)
                {
                    checkout.UnregisterProduct(
                        product);
                }
            }
        }

        contacts.Clear();
    }

    private void ResolveCheckout()
    {
        if (checkout != null)
        {
            return;
        }

        checkout =
            GetComponentInParent<
                ShopCheckout>();
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        Collider collider =
            GetComponent<Collider>();

        if (collider != null)
        {
            collider.isTrigger =
                true;
        }

        ResolveCheckout();
    }
#endif
}
