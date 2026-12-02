using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class GameManager : MonoBehaviour
{
    public List<Transform> points = new List<Transform>();
    public List<GameObject> monsterPool = new List<GameObject>();
    public int maxMonsters = 10;
    public GameObject monster;
    public float createTime = 3.0f;
    public GameObject health;

    public int maxAmmo = 30;
    public TMP_Text ammoText;
    public GameObject reloadButtonUI;
    public Image reloadProgressImage;
    public TMP_Text reloadText;

    public Image slowMotionOverlay;
    public Image tButtonFill;
    public GameObject aimingUI;

    [Header("Game Over UI")]
    public GameObject gameOverUI;
    public TMP_Text scoreText;
    public TMP_Text LastscoreText;

    public static GameManager instance;
    public static int totScore;

    private const float ReloadTime = 2.0f;
    private readonly List<GameObject> spawnedMonsters = new List<GameObject>();
    private bool isGameOver;
    private bool hasStarted;
    private int currentAmmo;
    private Coroutine reloadCoroutine;
    private float timeManipulationDuration;
    private float timeCooldownDuration;
    private float timeManipulationEndsAt;
    private float timeCooldownEndsAt;

    public int CurrentAmmo => currentAmmo;
    public bool IsReloading { get; private set; }
    public float TimeManipulationRemaining => Mathf.Max(0.0f, timeManipulationEndsAt - Time.time);
    public float TimeCooldownRemaining => IsTimeManipulationActive
        ? 0.0f
        : Mathf.Max(0.0f, timeCooldownEndsAt - Time.time);
    public bool IsTimeManipulationActive => TimeManipulationRemaining > 0.0f;
    public bool IsTimeCooldownActive => TimeCooldownRemaining > 0.0f;

    private int AmmoCapacity => Mathf.Max(0, maxAmmo);
    private bool CanRunGameplay => instance == this && isActiveAndEnabled && !IsGameOver;

    public bool IsGameOver
    {
        get => isGameOver;
        set
        {
            if (isGameOver == value)
                return;

            isGameOver = value;
            if (value)
            {
                StopGameplay();
                if (LastscoreText != null)
                    LastscoreText.text = FormatScore();
            }
            else
            {
                UpdateReloadUI(false);
                if (hasStarted && isActiveAndEnabled)
                    StartSpawning();
            }

            if (gameOverUI != null)
                gameOverUI.SetActive(value);
        }
    }

    void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        totScore = 0;
        currentAmmo = AmmoCapacity;
        if (gameOverUI != null)
            gameOverUI.SetActive(false);
        if (aimingUI != null)
            aimingUI.SetActive(false);
    }

    void OnEnable()
    {
        if (instance != this)
            return;

        PlayerCtrl.OnPlayerDie += OnPlayerDied;
        if (hasStarted)
        {
            UpdateReloadUI(false);
            StartSpawning();
        }
    }

    void OnDisable()
    {
        if (instance != this)
            return;

        PlayerCtrl.OnPlayerDie -= OnPlayerDied;
        StopGameplay();
    }

    void OnDestroy()
    {
        if (instance == this)
            instance = null;
    }

    void Start()
    {
        if (instance != this)
            return;

        Transform spawnPointGroup = GameObject.Find("SpawnPointGroup")?.transform;
        if (points == null)
            points = new List<Transform>();

        if (spawnPointGroup != null)
        {
            foreach (Transform point in spawnPointGroup)
            {
                if (!points.Contains(point))
                    points.Add(point);
            }
        }

        DisplayScore(0);
        UpdateAmmoUI();
        UpdateReloadUI(reloadCoroutine != null);
        UpdateTimeManipulationUI();
        hasStarted = true;
        StartSpawning();
    }

    private void OnPlayerDied()
    {
        IsGameOver = true;
    }

    private void StartSpawning()
    {
        if (!CanRunGameplay)
            return;

        if (monster != null && createTime > 0.0f && !float.IsInfinity(createTime))
            InvokeRepeating(nameof(CreateMonster), 2.0f, createTime);
        if (health != null)
            InvokeRepeating(nameof(CreateItem), 2.0f, 3.0f);
    }

    private Transform GetRandomSpawnPoint()
    {
        if (points == null)
            return null;

        points.RemoveAll(point => point == null);
        return points.Count == 0 ? null : points[Random.Range(0, points.Count)];
    }

    private void CreateMonster()
    {
        if (!CanRunGameplay || monster == null || maxMonsters <= 0)
            return;

        spawnedMonsters.RemoveAll(spawnedMonster => spawnedMonster == null);
        if (spawnedMonsters.Count >= maxMonsters)
            return;

        Transform point = GetRandomSpawnPoint();
        if (point != null)
            spawnedMonsters.Add(Instantiate(monster, point.position, point.rotation));
    }

    private void CreateItem()
    {
        if (!CanRunGameplay)
            return;

        Transform point = GetRandomSpawnPoint();
        if (point != null)
            SpawnRandomItem(point.position);
    }

    public void SpawnRandomItem(Vector3 spawnPosition)
    {
        if (!CanRunGameplay || health == null)
            return;

        GameObject item = Instantiate(health, spawnPosition, Quaternion.identity);
        Collider itemCollider = item.GetComponent<Collider>();
        if (itemCollider != null)
            item.transform.position += Vector3.up * itemCollider.bounds.extents.y;

        Destroy(item, 20.0f);
    }

    public void DisplayScore(int score)
    {
        if (IsGameOver)
            return;

        totScore += score;
        if (scoreText != null)
            scoreText.text = FormatScore();
    }

    private string FormatScore()
    {
        return $"<color=#00ff00>SCORE :</color> <color=#00ff00>{totScore:#,##0}</color>";
    }

    public void ShootBullet()
    {
        TryShootBullet();
    }

    public bool TryShootBullet()
    {
        if (!CanRunGameplay || IsReloading || currentAmmo <= 0)
            return false;

        currentAmmo--;
        UpdateAmmoUI();
        UpdateReloadUI(reloadCoroutine != null);
        return true;
    }

    private void UpdateAmmoUI()
    {
        if (ammoText != null)
            ammoText.text = $"Ammo: {currentAmmo}/{AmmoCapacity}";
    }

    private void UpdateReloadUI(bool showProgress)
    {
        bool showReload = isActiveAndEnabled && !IsGameOver;
        if (reloadButtonUI != null)
            reloadButtonUI.SetActive(showReload && (currentAmmo < AmmoCapacity || showProgress));
        if (reloadProgressImage != null)
            reloadProgressImage.gameObject.SetActive(showReload && showProgress);
        if (reloadText != null)
            reloadText.gameObject.SetActive(showReload && showProgress);
    }

    public void StartReload()
    {
        TryStartReload();
    }

    public bool TryStartReload()
    {
        if (!CanRunGameplay || IsReloading || currentAmmo >= AmmoCapacity)
            return false;

        // 이전 완료 메시지가 표시 중이면 이번 재장전에서 UI를 이어받습니다.
        if (reloadCoroutine != null)
            StopCoroutine(reloadCoroutine);

        IsReloading = true;
        if (aimingUI != null)
            aimingUI.SetActive(false);
        reloadCoroutine = StartCoroutine(ReloadCoroutine());
        return true;
    }

    private IEnumerator ReloadCoroutine()
    {
        if (reloadProgressImage != null)
            reloadProgressImage.fillAmount = 0.0f;
        if (reloadText != null)
            reloadText.text = "Reloading...";
        UpdateReloadUI(true);

        float endsAt = Time.time + ReloadTime;
        while (Time.time < endsAt)
        {
            if (reloadProgressImage != null)
                reloadProgressImage.fillAmount = 1.0f - (endsAt - Time.time) / ReloadTime;
            yield return null;
        }

        currentAmmo = AmmoCapacity;
        IsReloading = false;
        UpdateAmmoUI();
        if (reloadProgressImage != null)
            reloadProgressImage.fillAmount = 1.0f;
        if (reloadText != null)
            reloadText.text = "Reload Complete!";

        yield return new WaitForSeconds(1.0f);
        reloadCoroutine = null;
        UpdateReloadUI(false);
    }

    public void ActivateTimeManipulation()
    {
        PlayerCtrl player = FindObjectOfType<PlayerCtrl>();
        TryActivateTimeManipulation(player != null ? player.slowDuration : 10.0f,
            player != null ? player.slowCooldown : 5.0f);
    }

    public bool TryActivateTimeManipulation(float duration, float cooldown)
    {
        if (!CanRunGameplay || IsReloading || IsTimeManipulationActive || IsTimeCooldownActive ||
            !(duration > 0.0f) || !(cooldown >= 0.0f) || float.IsInfinity(duration) || float.IsInfinity(cooldown))
            return false;

        timeManipulationDuration = duration;
        timeCooldownDuration = cooldown;
        timeManipulationEndsAt = Time.time + duration;
        timeCooldownEndsAt = timeManipulationEndsAt + cooldown;
        UpdateTimeManipulationUI();
        return true;
    }

    private void UpdateTimeManipulationUI()
    {
        bool timeManipulationActive = IsTimeManipulationActive;
        bool cooldownActive = IsTimeCooldownActive;
        if (slowMotionOverlay != null)
            slowMotionOverlay.gameObject.SetActive(timeManipulationActive);
        if (tButtonFill != null)
        {
            if (timeManipulationActive)
                tButtonFill.fillAmount = 1.0f - TimeManipulationRemaining / timeManipulationDuration;
            else
                tButtonFill.fillAmount = cooldownActive ? TimeCooldownRemaining / timeCooldownDuration : 0.0f;
            tButtonFill.gameObject.SetActive(timeManipulationActive || cooldownActive);
        }
    }

    private void StopGameplay()
    {
        CancelInvoke(nameof(CreateMonster));
        CancelInvoke(nameof(CreateItem));

        if (reloadCoroutine != null)
            StopCoroutine(reloadCoroutine);
        reloadCoroutine = null;
        IsReloading = false;
        if (reloadProgressImage != null)
            reloadProgressImage.fillAmount = 0.0f;
        UpdateReloadUI(false);

        timeManipulationEndsAt = 0.0f;
        timeCooldownEndsAt = 0.0f;
        UpdateTimeManipulationUI();
        if (aimingUI != null)
            aimingUI.SetActive(false);
    }

    public void RestartCurrentScene()
    {
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    void Update()
    {
        if (aimingUI != null)
            aimingUI.SetActive(!IsGameOver && !IsReloading && Input.GetKey(KeyCode.Tab));
        UpdateTimeManipulationUI();
    }
}
