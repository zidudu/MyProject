using System.Collections;
using UnityEngine;

[RequireComponent(typeof(AudioSource))]
public class FirePos : MonoBehaviour
{
    public GameObject bullet;
    public Transform firePos;
    public AudioClip fireSfx;

    private const float Range = 20.0f;
    private const int MonsterBodyMask = 1 << 6;
    // MONSTER_PUNCH, Player, Camera는 총알을 막지 않습니다.
    [SerializeField]
    private LayerMask obstructionMask = Physics.DefaultRaycastLayers & ~((1 << 7) | (1 << 8) | (1 << 9));

    private AudioSource fireAudio;
    private MeshRenderer muzzleFlash;
    private Coroutine muzzleFlashCoroutine;
    private PlayerCtrl player;

    void Start()
    {
        fireAudio = GetComponent<AudioSource>();
        player = GetComponentInParent<PlayerCtrl>();
        if (firePos == null)
            return;

        if (player == null)
            player = firePos.GetComponentInParent<PlayerCtrl>();
        muzzleFlash = firePos.GetComponentInChildren<MeshRenderer>();
        if (muzzleFlash != null)
            muzzleFlash.enabled = false;
    }

    // 같은 프레임의 사망과 재장전 입력을 먼저 처리합니다.
    void LateUpdate()
    {
        if (firePos == null)
            return;

        Debug.DrawRay(firePos.position, firePos.forward * Range, Color.green);
        if (!Input.GetKey(KeyCode.Tab) || !Input.GetMouseButtonDown(0) || bullet == null)
            return;
        if (player != null && player.IsDead)
            return;

        GameManager gameManager = GameManager.instance;
        if (gameManager == null || !gameManager.TryShootBullet())
            return;

        if (player != null)
            player.PlayerAnim(0.0f, 0.0f, "SHOOT");

        DamageTarget();
        Fire();
    }

    private void DamageTarget()
    {
        if (!Physics.Raycast(firePos.position, firePos.forward, out RaycastHit hit, Range, MonsterBodyMask))
            return;

        MonsterCtrl target = hit.collider.GetComponentInParent<MonsterCtrl>();
        if (target == null)
            return;

        // 몬스터보다 가까운 실체 콜라이더만 발사를 차단합니다.
        int blockerLayers = obstructionMask.value & ~MonsterBodyMask;
        foreach (RaycastHit blocker in Physics.RaycastAll(firePos.position, firePos.forward,
            hit.distance, blockerLayers, QueryTriggerInteraction.Ignore))
        {
            Collider collider = blocker.collider;
            if (collider.CompareTag("BULLET") || (player != null && collider.transform.IsChildOf(player.transform)))
                continue;

            return;
        }

        target.OnDamage(hit.point, hit.normal);
    }

    private void Fire()
    {
        Instantiate(bullet, firePos.position, firePos.rotation);
        if (fireSfx != null)
            fireAudio.PlayOneShot(fireSfx, 1.0f);

        if (muzzleFlash == null)
            return;
        if (muzzleFlashCoroutine != null)
            StopCoroutine(muzzleFlashCoroutine);
        muzzleFlashCoroutine = StartCoroutine(ShowMuzzleFlash());
    }

    private IEnumerator ShowMuzzleFlash()
    {
        Vector2 offset = new Vector2(Random.Range(0, 2), Random.Range(0, 2)) * 0.5f;
        Material material = muzzleFlash.material;
        if (material != null)
            material.mainTextureOffset = offset;

        muzzleFlash.transform.localRotation = Quaternion.Euler(0, 0, Random.Range(0, 360));
        muzzleFlash.transform.localScale = Vector3.one * Random.Range(1.0f, 2.0f);
        muzzleFlash.enabled = true;

        yield return new WaitForSeconds(0.2f);

        if (muzzleFlash != null)
            muzzleFlash.enabled = false;
        muzzleFlashCoroutine = null;
    }

    void OnDisable()
    {
        if (muzzleFlashCoroutine != null)
            StopCoroutine(muzzleFlashCoroutine);
        muzzleFlashCoroutine = null;
        if (muzzleFlash != null)
            muzzleFlash.enabled = false;
    }
}
