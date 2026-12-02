using UnityEngine;

[RequireComponent(typeof(AudioSource))]
public class RemoveBullet : MonoBehaviour
{
    public GameObject sparkEffect;

    private void Awake()
    {
        Rigidbody body = GetComponent<Rigidbody>();
        if (body != null)
        {
            body.constraints |= RigidbodyConstraints.FreezeRotation;
        }
    }

    private void OnCollisionEnter(Collision coll)
    {
        if (!coll.collider.CompareTag("BULLET") && !coll.gameObject.CompareTag("BULLET"))
        {
            return;
        }

        Rigidbody bulletBody = coll.rigidbody;
        if (bulletBody != null)
        {
            bulletBody.isKinematic = true;
        }

        if (sparkEffect != null && coll.contactCount > 0)
        {
            ContactPoint contact = coll.GetContact(0);
            Quaternion rotation = Quaternion.LookRotation(-contact.normal);
            GameObject spark = Instantiate(sparkEffect, contact.point, rotation);
            Destroy(spark, 0.5f);
        }

        Destroy(coll.gameObject);
    }
}
