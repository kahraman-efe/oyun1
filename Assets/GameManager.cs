using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using TMPro;

public class GameManager : MonoBehaviour
{
    enum Phase { Betting, Dealing, PlayerTurn, DealerTurn, RoundOver }
    enum Outcome { Blackjack, Win, Push, Lose }

    [Header("Referanslar")]
    public Deck deckScript;
    public Transform playerCardArea;
    public Transform dealerCardArea;
    public GameObject cardPrefab;
    [Tooltip("Krupiyenin kapalı kartında görünecek kart arkası")]
    public Sprite cardBackSprite;
    public BlackjackSounds sounds; // Boşsa otomatik eklenir

    [Header("Yazılar")]
    public TMP_Text playerScoreText;
    public TMP_Text dealerScoreText;
    public TMP_Text infoText;

    [Header("Butonlar")]
    public Button hitButton;
    public Button standButton;
    public Button restartButton;

    [Header("Bahis")]
    public int startingBalance = 1000;
    public int[] chipValues = { 10, 50, 100, 500 };
    [Tooltip("Blackjack'te bahsin kaç katı kazanılır (klasik kural 3:2 = 1.5)")]
    public float blackjackPayout = 1.5f;

    [Header("Görünüm")]
    [Tooltip("Açıkken oyun başında arayüz düzenli bir masa yerleşimine taşınır")]
    public bool autoLayout = true;
    public Sprite backgroundSprite;
    public Sprite tableSprite;

    [Header("Zamanlama (saniye)")]
    public float dealDelay = 0.35f;
    public float dealerDrawDelay = 0.6f;
    public float cardAnimDuration = 0.2f;

    [Header("Renkler")]
    public Color winColor = new Color(0.35f, 0.9f, 0.4f);
    public Color loseColor = new Color(1f, 0.4f, 0.4f);
    public Color tieColor = Color.white;
    public Color goldColor = new Color(1f, 0.84f, 0.3f);

    // ---- Oyun durumu ----
    readonly List<Card> playerHand = new List<Card>();
    readonly List<Card> dealerHand = new List<Card>();
    Phase phase;
    Image holeCardImage;
    bool holeCardHidden;
    int balance, currentBet, lastBet;
    int wins, losses, pushes;
    bool doubled;

    // ---- Koddan oluşturulan arayüz ----
    Transform canvas;
    GameObject resultPanel;
    TMP_Text balanceText, betText, statsText, hintText;
    Button doubleButton, dealButton, clearBetButton;
    readonly List<Button> chipButtons = new List<Button>();

    // ---- Kayıt anahtarları (PlayerPrefs) ----
    const string KeyBalance = "Yirmibir_Jeton";
    const string KeyWins = "Yirmibir_Galibiyet";
    const string KeyLosses = "Yirmibir_Maglubiyet";
    const string KeyPushes = "Yirmibir_Beraberlik";
    const string KeyLastBet = "Yirmibir_SonBahis";

    int MinChip => chipValues != null && chipValues.Length > 0 ? Mathf.Min(chipValues) : 1;

    // =====================================================================
    //  UNITY
    // =====================================================================

    void Awake()
    {
        if (sounds == null) sounds = GetComponent<BlackjackSounds>();
        if (sounds == null) sounds = gameObject.AddComponent<BlackjackSounds>();

        LoadProgress();
        BuildUI();
    }

    void Start()
    {
        GoToBetting();
    }

    void Update()
    {
        // Fareyle tıklanan buton seçili kalmasın; yoksa Enter'a basınca o buton da tetiklenir
        if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null)
            EventSystem.current.SetSelectedGameObject(null);

        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        bool confirm = kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame;

        switch (phase)
        {
            case Phase.Betting:
                for (int i = 0; i < chipValues.Length && i < 9; i++)
                {
                    if (kb[Key.Digit1 + i].wasPressedThisFrame || kb[Key.Numpad1 + i].wasPressedThisFrame)
                        AddBet(chipValues[i]);
                }
                if (kb.backspaceKey.wasPressedThisFrame) ClearBet();
                if (confirm) OnDealButton();
                break;

            case Phase.PlayerTurn:
                if (kb.hKey.wasPressedThisFrame) OnHitButton();
                else if (kb.sKey.wasPressedThisFrame) OnStandButton();
                else if (kb.dKey.wasPressedThisFrame) OnDoubleButton();
                break;

            case Phase.RoundOver:
                if (confirm || kb.rKey.wasPressedThisFrame) OnRestartButton();
                break;
        }
    }

    // =====================================================================
    //  BUTONLAR (sahnedeki OnClick bağlantıları bu isimleri kullanıyor)
    // =====================================================================

    public void StartGame() => GoToBetting();

    public void OnRestartButton()
    {
        if (phase != Phase.RoundOver) return;
        GoToBetting();
    }

    public void OnDealButton()
    {
        if (phase != Phase.Betting || currentBet <= 0 || currentBet > balance) return;

        balance -= currentBet;
        lastBet = currentBet;
        SaveProgress();
        sounds.PlayChip();
        StartCoroutine(DealRound());
    }

    public void OnHitButton()
    {
        if (phase != Phase.PlayerTurn) return;
        StartCoroutine(PlayerHit());
    }

    public void OnStandButton()
    {
        if (phase != Phase.PlayerTurn) return;
        StartCoroutine(DealerTurn());
    }

    public void OnDoubleButton()
    {
        if (phase != Phase.PlayerTurn || !CanDouble()) return;

        balance -= currentBet;
        currentBet *= 2;
        doubled = true;
        SaveProgress();
        sounds.PlayChip();
        StartCoroutine(DoubleDown());
    }

    public void AddBet(int amount)
    {
        if (phase != Phase.Betting) return;
        int newBet = Mathf.Min(currentBet + amount, balance);
        if (newBet == currentBet) return;
        currentBet = newBet;
        sounds.PlayChip();
        RefreshUI();
    }

    public void ClearBet()
    {
        if (phase != Phase.Betting || currentBet == 0) return;
        currentBet = 0;
        RefreshUI();
    }

    // Inspector'da bileşenin ⋮ menüsünden çalıştırılabilir
    [ContextMenu("İlerlemeyi Sıfırla (jeton + istatistik)")]
    public void ResetProgress()
    {
        PlayerPrefs.DeleteKey(KeyBalance);
        PlayerPrefs.DeleteKey(KeyWins);
        PlayerPrefs.DeleteKey(KeyLosses);
        PlayerPrefs.DeleteKey(KeyPushes);
        PlayerPrefs.DeleteKey(KeyLastBet);
        PlayerPrefs.Save();
        LoadProgress();
        if (Application.isPlaying) GoToBetting();
    }

    // =====================================================================
    //  OYUN AKIŞI
    // =====================================================================

    void GoToBetting()
    {
        StopAllCoroutines();
        phase = Phase.Betting;
        doubled = false;
        ClearTable();

        if (balance < MinChip)
        {
            balance = startingBalance;
            SaveProgress();
            ShowMessage("Jetonların bitti!\n<size=70%>" + startingBalance + " jetonla yeniden başlıyorsun</size>", goldColor, true);
        }
        else
        {
            ShowMessage("Bahsini seç, sonra DAĞIT'a bas", tieColor, false);
        }

        currentBet = Mathf.Clamp(lastBet, 0, balance);
        RefreshUI();
    }

    IEnumerator DealRound()
    {
        phase = Phase.Dealing;
        ClearTable();
        deckScript.ResetDeck(); // Her elde taze ve karışık deste
        HideMessage();
        RefreshUI();

        // Oyuncu, krupiye, oyuncu, krupiye (kapalı)
        DealCard(playerHand, playerCardArea, false);
        UpdateScores();
        yield return new WaitForSeconds(dealDelay);

        DealCard(dealerHand, dealerCardArea, false);
        UpdateScores();
        yield return new WaitForSeconds(dealDelay);

        DealCard(playerHand, playerCardArea, false);
        UpdateScores();
        yield return new WaitForSeconds(dealDelay);

        holeCardImage = DealCard(dealerHand, dealerCardArea, true);
        holeCardHidden = true;
        UpdateScores();
        yield return new WaitForSeconds(dealDelay);

        bool playerBJ = IsBlackjack(playerHand);
        bool dealerBJ = IsBlackjack(dealerHand);

        if (playerBJ || dealerBJ)
        {
            yield return RevealHoleCard();

            if (playerBJ && dealerBJ) Settle(Outcome.Push, "İKİNİZDE DE BLACKJACK! BERABERE");
            else if (playerBJ) Settle(Outcome.Blackjack, "BLACKJACK! KAZANDIN!");
            else Settle(Outcome.Lose, "KRUPİYEDE BLACKJACK! KAYBETTİN...");
            yield break;
        }

        phase = Phase.PlayerTurn;
        RefreshUI();
    }

    IEnumerator PlayerHit()
    {
        phase = Phase.Dealing;
        RefreshUI();

        DealCard(playerHand, playerCardArea, false);
        UpdateScores();
        yield return new WaitForSeconds(cardAnimDuration);

        int total = CalculateHandValue(playerHand);
        if (total > 21)
        {
            yield return RevealHoleCard();
            Settle(Outcome.Lose, "BATTIN! (21'i geçtin)");
        }
        else if (total == 21)
        {
            yield return DealerTurn(); // 21'e ulaştın, otomatik dur
        }
        else
        {
            phase = Phase.PlayerTurn;
            RefreshUI();
        }
    }

    IEnumerator DoubleDown()
    {
        phase = Phase.Dealing;
        RefreshUI();

        // İkiye katlayınca sadece bir kart çekilir
        DealCard(playerHand, playerCardArea, false);
        UpdateScores();
        yield return new WaitForSeconds(dealDelay);

        if (CalculateHandValue(playerHand) > 21)
        {
            yield return RevealHoleCard();
            Settle(Outcome.Lose, "BATTIN! (21'i geçtin)");
        }
        else
        {
            yield return DealerTurn();
        }
    }

    IEnumerator DealerTurn()
    {
        phase = Phase.DealerTurn;
        RefreshUI();

        yield return RevealHoleCard();
        yield return new WaitForSeconds(dealerDrawDelay);

        // Krupiye 17 olana kadar çeker
        while (CalculateHandValue(dealerHand) < 17)
        {
            DealCard(dealerHand, dealerCardArea, false);
            UpdateScores();
            yield return new WaitForSeconds(dealerDrawDelay);
        }

        int playerVal = CalculateHandValue(playerHand);
        int dealerVal = CalculateHandValue(dealerHand);

        if (dealerVal > 21) Settle(Outcome.Win, "KRUPİYE BATTI! KAZANDIN!");
        else if (playerVal > dealerVal) Settle(Outcome.Win, "KAZANDIN!");
        else if (playerVal < dealerVal) Settle(Outcome.Lose, "KAYBETTİN...");
        else Settle(Outcome.Push, "BERABERE!");
    }

    // Eli bitirir, ödemeyi yapar, istatistikleri günceller
    void Settle(Outcome outcome, string message)
    {
        int payout = 0;
        Color color = tieColor;

        switch (outcome)
        {
            case Outcome.Blackjack:
                payout = currentBet + Mathf.RoundToInt(currentBet * blackjackPayout);
                wins++;
                color = goldColor;
                sounds.PlayBlackjack();
                break;
            case Outcome.Win:
                payout = currentBet * 2;
                wins++;
                color = winColor;
                sounds.PlayWin();
                break;
            case Outcome.Push:
                payout = currentBet; // bahis geri verilir
                pushes++;
                color = tieColor;
                sounds.PlayPush();
                break;
            case Outcome.Lose:
                losses++;
                color = loseColor;
                sounds.PlayLose();
                break;
        }

        balance += payout;
        int net = payout - currentBet;
        string netText = net > 0 ? "+" + net : net < 0 ? net.ToString() : "±0";

        phase = Phase.RoundOver;
        SaveProgress();
        UpdateScores();
        ShowMessage(message + "\n<size=70%>" + netText + " jeton</size>", color, true);
        RefreshUI();
    }

    // =====================================================================
    //  KARTLAR
    // =====================================================================

    void ClearTable()
    {
        foreach (Transform child in playerCardArea) Destroy(child.gameObject);
        foreach (Transform child in dealerCardArea) Destroy(child.gameObject);
        playerHand.Clear();
        dealerHand.Clear();
        holeCardImage = null;
        holeCardHidden = false;
        UpdateScores();
    }

    Image DealCard(List<Card> hand, Transform area, bool faceDown)
    {
        Card cardData = deckScript.Draw();
        if (cardData == null) return null;
        hand.Add(cardData);

        // Çok kart olunca kartlar birbirinin üstüne binsin, masadan taşmasın
        HorizontalLayoutGroup layout = area.GetComponent<HorizontalLayoutGroup>();
        if (layout != null) layout.spacing = hand.Count > 6 ? -70f : hand.Count > 4 ? -35f : 12f;

        GameObject newCard = Instantiate(cardPrefab, area);
        Image img = newCard.GetComponent<Image>();
        img.preserveAspect = true;

        if (faceDown)
        {
            if (cardBackSprite != null) img.sprite = cardBackSprite;
            else { img.sprite = null; img.color = new Color(0.15f, 0.25f, 0.6f); }
        }
        else
        {
            img.sprite = cardData.sprite;
        }

        sounds.PlayDeal();
        StartCoroutine(PopIn(newCard.transform));
        return img;
    }

    IEnumerator RevealHoleCard()
    {
        if (!holeCardHidden || holeCardImage == null) yield break;
        holeCardHidden = false;
        sounds.PlayFlip();

        Transform t = holeCardImage.transform;
        float half = cardAnimDuration / 2f;

        for (float time = 0; time < half; time += Time.deltaTime)
        {
            t.localScale = new Vector3(1f - time / half, 1f, 1f);
            yield return null;
        }

        holeCardImage.color = Color.white;
        holeCardImage.sprite = dealerHand[1].sprite;
        UpdateScores();

        for (float time = 0; time < half; time += Time.deltaTime)
        {
            t.localScale = new Vector3(time / half, 1f, 1f);
            yield return null;
        }
        t.localScale = Vector3.one;
    }

    IEnumerator PopIn(Transform t)
    {
        for (float time = 0; time < cardAnimDuration; time += Time.deltaTime)
        {
            if (t == null) yield break;
            float p = time / cardAnimDuration;
            float s = 1f + 2.2f * Mathf.Pow(p - 1f, 3) + 1.2f * Mathf.Pow(p - 1f, 2); // ease-out-back
            t.localScale = Vector3.one * s;
            yield return null;
        }
        if (t != null) t.localScale = Vector3.one;
    }

    // =====================================================================
    //  HESAPLAMA
    // =====================================================================

    int CalculateHandValue(List<Card> hand)
    {
        int total = 0;
        int aceCount = 0;
        foreach (Card card in hand)
        {
            total += card.value;
            if (card.IsAce) aceCount++;
        }
        while (total > 21 && aceCount > 0)
        {
            total -= 10;
            aceCount--;
        }
        return total;
    }

    bool IsBlackjack(List<Card> hand) => hand.Count == 2 && CalculateHandValue(hand) == 21;

    bool CanDouble() => playerHand.Count == 2 && balance >= currentBet && !doubled;

    // =====================================================================
    //  ARAYÜZ GÜNCELLEME
    // =====================================================================

    void UpdateScores()
    {
        if (playerScoreText != null)
            playerScoreText.text = playerHand.Count == 0 ? "" : "SEN: " + CalculateHandValue(playerHand);

        if (dealerScoreText != null)
        {
            if (dealerHand.Count == 0) dealerScoreText.text = "";
            else if (holeCardHidden) dealerScoreText.text = "KRUPİYE: " + dealerHand[0].value + " + ?";
            else dealerScoreText.text = "KRUPİYE: " + CalculateHandValue(dealerHand);
        }
    }

    void RefreshUI()
    {
        bool betting = phase == Phase.Betting;
        bool inRound = phase == Phase.Dealing || phase == Phase.PlayerTurn || phase == Phase.DealerTurn;

        for (int i = 0; i < chipButtons.Count; i++)
        {
            chipButtons[i].gameObject.SetActive(betting);
            chipButtons[i].interactable = currentBet < balance;
        }
        clearBetButton.gameObject.SetActive(betting);
        clearBetButton.interactable = currentBet > 0;
        dealButton.gameObject.SetActive(betting);
        dealButton.interactable = currentBet > 0;

        hitButton.gameObject.SetActive(inRound);
        standButton.gameObject.SetActive(inRound);
        doubleButton.gameObject.SetActive(inRound);
        hitButton.interactable = phase == Phase.PlayerTurn;
        standButton.interactable = phase == Phase.PlayerTurn;
        doubleButton.interactable = phase == Phase.PlayerTurn && CanDouble();

        restartButton.gameObject.SetActive(phase == Phase.RoundOver);

        balanceText.text = "Jeton: " + balance;
        betText.text = "Bahis: " + currentBet + (doubled ? "  (x2)" : "");
        statsText.text = "Galibiyet: " + wins + "    Mağlubiyet: " + losses + "    Beraberlik: " + pushes;
    }

    void ShowMessage(string message, Color color, bool pop)
    {
        if (resultPanel != null) resultPanel.SetActive(true);
        infoText.text = message;
        infoText.color = color;
        infoText.transform.localScale = Vector3.one;
        if (pop) StartCoroutine(PopIn(infoText.transform));
    }

    void HideMessage()
    {
        infoText.text = "";
        if (resultPanel != null) resultPanel.SetActive(false);
    }

    // =====================================================================
    //  KAYIT
    // =====================================================================

    void LoadProgress()
    {
        balance = PlayerPrefs.GetInt(KeyBalance, startingBalance);
        wins = PlayerPrefs.GetInt(KeyWins, 0);
        losses = PlayerPrefs.GetInt(KeyLosses, 0);
        pushes = PlayerPrefs.GetInt(KeyPushes, 0);
        lastBet = PlayerPrefs.GetInt(KeyLastBet, chipValues.Length > 1 ? chipValues[1] : MinChip);
    }

    void SaveProgress()
    {
        PlayerPrefs.SetInt(KeyBalance, balance);
        PlayerPrefs.SetInt(KeyWins, wins);
        PlayerPrefs.SetInt(KeyLosses, losses);
        PlayerPrefs.SetInt(KeyPushes, pushes);
        PlayerPrefs.SetInt(KeyLastBet, lastBet);
        PlayerPrefs.Save();
    }

    // =====================================================================
    //  ARAYÜZ KURULUMU (oyun başlarken bir kez çalışır)
    // =====================================================================

    void BuildUI()
    {
        canvas = hitButton.GetComponentInParent<Canvas>().rootCanvas.transform;

        Transform infoParent = infoText.transform.parent;
        if (infoParent != canvas && infoParent.GetComponent<Image>() != null)
            resultPanel = infoParent.gameObject;

        Color buttonTextColor = new Color(0.15f, 0.15f, 0.15f);

        if (autoLayout)
        {
            // Arka plan ve masa (en arkada)
            Image bg = MakeImage("Arkaplan", backgroundSprite, backgroundSprite != null ? Color.white : new Color(0.1f, 0.27f, 0.33f));
            Stretch((RectTransform)bg.transform, 0f);
            bg.transform.SetSiblingIndex(0);

            Image table = MakeImage("Masa", tableSprite, tableSprite != null ? Color.white : new Color(0.05f, 0.42f, 0.15f));
            table.preserveAspect = tableSprite != null;
            Place(table.transform, new Vector2(0, 40), new Vector2(1600, 748));
            table.transform.SetSiblingIndex(1);

            // Kart alanları
            Place(dealerCardArea, new Vector2(0, 190), new Vector2(1100, 200));
            Place(playerCardArea, new Vector2(0, -130), new Vector2(1100, 200));
            MakeTransparent(dealerCardArea);
            MakeTransparent(playerCardArea);

            // Skor yazıları
            StyleText(dealerScoreText, 40, Color.white, TextAlignmentOptions.Center);
            Place(dealerScoreText.transform, new Vector2(0, 335), new Vector2(600, 60));
            StyleText(playerScoreText, 40, Color.white, TextAlignmentOptions.Center);
            Place(playerScoreText.transform, new Vector2(0, -275), new Vector2(600, 60));

            // Sonuç paneli
            if (resultPanel != null)
            {
                Place(resultPanel.transform, new Vector2(0, 30), new Vector2(820, 120));
                resultPanel.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.55f);
                Stretch(infoText.rectTransform, 12f);
            }
            else
            {
                Place(infoText.transform, new Vector2(0, 30), new Vector2(820, 120));
            }
            infoText.alignment = TextAlignmentOptions.Center;
            infoText.enableAutoSizing = true;
            infoText.fontSizeMin = 20;
            infoText.fontSizeMax = 46;

            // Mevcut butonlar
            StyleButton(hitButton, "KART ÇEK", new Color(0.55f, 0.95f, 0.6f), buttonTextColor);
            StyleButton(standButton, "DUR", new Color(1f, 0.62f, 0.55f), buttonTextColor);
            StyleButton(restartButton, "YENİ EL", goldColor, buttonTextColor);
        }

        // ---- Yeni butonlar ----
        doubleButton = CloneButton("DoubleButton", "İKİYE KATLA", goldColor, OnDoubleButton);

        Color[] chipColors =
        {
            new Color(0.95f, 0.95f, 0.95f),
            new Color(1f, 0.6f, 0.6f),
            new Color(0.6f, 0.75f, 1f),
            new Color(0.82f, 0.65f, 1f),
        };
        for (int i = 0; i < chipValues.Length; i++)
        {
            int value = chipValues[i]; // closure için yerel kopya
            Button chip = CloneButton("Chip_" + value, "+" + value, chipColors[i % chipColors.Length], () => AddBet(value));
            chipButtons.Add(chip);
        }
        clearBetButton = CloneButton("ClearBetButton", "TEMİZLE", new Color(0.78f, 0.78f, 0.78f), ClearBet);
        dealButton = CloneButton("DealButton", "DAĞIT", goldColor, OnDealButton);

        // ---- Buton yerleşimi ----
        if (autoLayout)
        {
            PlaceRow(new List<Button> { hitButton, standButton, doubleButton }, -420f, 240f, new Vector2(220, 64));
            Place(restartButton.transform, new Vector2(0, -420), new Vector2(240, 64));
        }
        else
        {
            RectTransform s = (RectTransform)standButton.transform;
            Place(doubleButton.transform, s.anchoredPosition + new Vector2(200, 0), s.sizeDelta);
        }
        List<Button> betRow = new List<Button>(chipButtons) { clearBetButton, dealButton };
        PlaceRow(betRow, -420f, 180f, new Vector2(165, 64));

        // ---- Yeni yazılar ----
        balanceText = CloneText("BalanceText", 40, goldColor, TextAlignmentOptions.Left);
        PlaceCorner(balanceText.transform, new Vector2(0, 1), new Vector2(40, -25), new Vector2(500, 60));

        betText = CloneText("BetText", 32, Color.white, TextAlignmentOptions.Left);
        PlaceCorner(betText.transform, new Vector2(0, 1), new Vector2(40, -85), new Vector2(500, 50));

        statsText = CloneText("StatsText", 28, new Color(0.85f, 0.9f, 0.95f), TextAlignmentOptions.Right);
        PlaceCorner(statsText.transform, new Vector2(1, 1), new Vector2(-40, -30), new Vector2(900, 50));

        hintText = CloneText("HintText", 22, new Color(1f, 1f, 1f, 0.55f), TextAlignmentOptions.Center);
        PlaceCorner(hintText.transform, new Vector2(0.5f, 0), new Vector2(0, 22), new Vector2(1700, 36));
        hintText.text = "1-" + Mathf.Min(chipValues.Length, 9) + ": Jeton    Enter: Dağıt / Yeni El    H: Kart Çek    S: Dur    D: İkiye Katla    Backspace: Bahsi Temizle";
    }

    // ---- Arayüz yardımcıları ----

    Image MakeImage(string name, Sprite sprite, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.layer = canvas.gameObject.layer;
        go.transform.SetParent(canvas, false);
        Image img = go.GetComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    Button CloneButton(string name, string label, Color color, UnityAction action)
    {
        GameObject go = Instantiate(hitButton.gameObject, canvas);
        go.name = name;
        Button b = go.GetComponent<Button>();
        b.onClick = new Button.ButtonClickedEvent(); // HIT'ten kopyalanan tıklama bağlantısını temizle
        b.onClick.AddListener(action);
        StyleButton(b, label, color, new Color(0.15f, 0.15f, 0.15f));
        return b;
    }

    TMP_Text CloneText(string name, float size, Color color, TextAlignmentOptions align)
    {
        GameObject go = Instantiate(playerScoreText.gameObject, canvas);
        go.name = name;
        TMP_Text t = go.GetComponent<TMP_Text>();
        StyleText(t, size, color, align);
        t.raycastTarget = false;
        return t;
    }

    static void StyleButton(Button b, string label, Color color, Color textColor)
    {
        b.image.color = color;
        TMP_Text t = b.GetComponentInChildren<TMP_Text>(true);
        if (t != null)
        {
            t.text = label;
            t.enableAutoSizing = false;
            t.fontSize = 26;
            t.fontStyle = FontStyles.Bold;
            t.color = textColor;
            t.alignment = TextAlignmentOptions.Center;
        }
    }

    static void StyleText(TMP_Text t, float size, Color color, TextAlignmentOptions align)
    {
        t.enableAutoSizing = false;
        t.fontSize = size;
        t.color = color;
        t.fontStyle = FontStyles.Bold;
        t.alignment = align;
    }

    static void MakeTransparent(Transform t)
    {
        Image img = t.GetComponent<Image>();
        if (img != null) img.color = new Color(1f, 1f, 1f, 0f);
    }

    static void Place(Transform t, Vector2 pos, Vector2 size)
    {
        RectTransform rt = (RectTransform)t;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }

    static void PlaceCorner(Transform t, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        RectTransform rt = (RectTransform)t;
        rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }

    static void Stretch(RectTransform rt, float padding)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(padding, padding);
        rt.offsetMax = new Vector2(-padding, -padding);
    }

    static void PlaceRow(List<Button> buttons, float y, float spacing, Vector2 size)
    {
        float start = -(buttons.Count - 1) * spacing / 2f;
        for (int i = 0; i < buttons.Count; i++)
            Place(buttons[i].transform, new Vector2(start + i * spacing, y), size);
    }
}
