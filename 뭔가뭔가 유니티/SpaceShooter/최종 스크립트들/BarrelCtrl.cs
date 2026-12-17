using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class BarrelCtrl : MonoBehaviour
{
    private const int MaxHp = 100;
    private const int BulletDamage = 50;
    private const int ExplosionLayers = (1 << 3) | (1 << 6); // BARREL, MONSTER_BODY

    public GameObject expEffect;
    public Texture[] textures;
    public float radius = 10.0f;
    public Slider hpSlider;
    public AudioClip fireSfx;

    private readonly HashSet<GameObject> hitBullets = new HashSet<GameObject>();
    private AudioSource audioSource;
    private int hp = MaxHp;
    private bool hasExploded;

    private void Start()
    {
        audioSource = GetComponent<AudioSource>();
        MeshRenderer meshRenderer = GetComponentInChildren<MeshRenderer>();
        if (meshRenderer != null && textures != null && textures.Length > 0)
        {
            meshRenderer.material.mainTexture = textures[Random.Range(0, textures.Length)];
        }

        UpdateHealthBar();
    }

    private void OnCollisionEnter(Collision coll)
    {
        if (hasExploded || (!coll.collider.CompareTag("BULLET") && !coll.gameObject.CompareTag("BULLET")))
        {
            return;
        }

        if (!hitBullets.Add(coll.gameObject))
        {
            return;
        }

        hp = Mathf.Max(0, hp - BulletDamage);
        UpdateHealthBar();
        if (hp == 0)
        {
            ExpBarrel();
        }
    }

    private void ExpBarrel()
    {
        if (hasExploded)
        {
            return;
        }

        hasExploded = true;
        Vector3 position = transform.position;
        if (expEffect != null)
        {
            GameObject effect = Instantiate(expEffect, position, Quaternion.identity);
            Destroy(effect, 2.0f);
        }

        if (audioSource != null && fireSfx != null)
        {
            audioSource.PlayOneShot(fireSfx, 1.0f);
        }

        IndirectDamage(position);
        Destroy(gameObject, 3.0f);
    }

    private void IndirectDamage(Vector3 position)
    {
        var affectedMonsters = new HashSet<MonsterCtrl>();
        var affectedBarrels = new HashSet<Rigidbody>();
        Collider[] colliders = Physics.OverlapSphere(position, radius, ExplosionLayers);
        foreach (Collider collider in colliders)
        {
            MonsterCtrl monster = collider.GetComponentInParent<MonsterCtrl>();
            if (monster != null)
            {
                if (affectedMonsters.Add(monster))
                {
                    monster.ApplyExplosion(position, radius);
                }

                continue;
            }

            Rigidbody body = collider.attachedRigidbody;
            BarrelCtrl barrel = collider.GetComponentInParent<BarrelCtrl>();
            if (body == null || barrel == this ||
                (barrel == null && !body.CompareTag("BARREL") && !collider.CompareTag("BARREL")) ||
                !affectedBarrels.Add(body))
            {
                continue;
            }

            body.mass = 1.0f;
            body.constraints = RigidbodyConstraints.None;
            body.AddExplosionForce(1500.0f, position, radius, 1200.0f);
        }
    }

    private void UpdateHealthBar()
    {
        if (hpSlider != null)
        {
            hpSlider.value = (float)hp / MaxHp;
        }
    }
}
