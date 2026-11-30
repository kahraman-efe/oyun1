using System.Collections.Generic;
using UnityEngine;

public class Deck : MonoBehaviour
{
    // Kartların tutulduğu deste
    public List<Card> deck = new List<Card>();

    // Inspector'dan doldurulan liste (52 kart: Hearts, Spades, Clubs, Diamonds sırasıyla, her biri A..K)
    public Sprite[] cardSprites;

    public int Count => deck.Count;

    void Awake()
    {
        ResetDeck();
    }

    // Desteyi 52 kartla yeniden oluşturup karıştırır
    public void ResetDeck()
    {
        deck.Clear();
        CreateDeck();
        Shuffle();
    }

    void CreateDeck()
    {
        if (cardSprites == null || cardSprites.Length < 52)
        {
            Debug.LogError("HATA: Inspector'da 'Card Sprites' listesine 52 kart yüklenmemiş! Şu anki sayı: "
                           + (cardSprites == null ? 0 : cardSprites.Length));
            return;
        }

        string[] suits = { "Hearts", "Spades", "Clubs", "Diamonds" }; // Sıralama önemli!
        string[] ranks = { "A", "2", "3", "4", "5", "6", "7", "8", "9", "10", "J", "Q", "K" };

        int spriteIndex = 0;
        foreach (string suit in suits)
        {
            foreach (string rank in ranks)
            {
                Card c = new Card();
                c.name = rank + "_" + suit;

                if (rank == "A") c.value = 11;
                else if (rank == "J" || rank == "Q" || rank == "K") c.value = 10;
                else c.value = int.Parse(rank);

                c.sprite = cardSprites[spriteIndex];
                spriteIndex++;
                deck.Add(c);
            }
        }
    }

    // Fisher-Yates karıştırma: her sıralamanın çıkma olasılığı eşittir
    public void Shuffle()
    {
        for (int i = deck.Count - 1; i > 0; i--)
        {
            int rand = Random.Range(0, i + 1);
            Card temp = deck[i];
            deck[i] = deck[rand];
            deck[rand] = temp;
        }
    }

    // Desteden en üstteki kartı çeker. Deste biterse otomatik yenilenir.
    public Card Draw()
    {
        if (deck.Count == 0)
        {
            Debug.Log("Deste bitti, yeniden karıştırılıyor.");
            ResetDeck();
            if (deck.Count == 0) return null; // Sprite'lar eksikse
        }

        Card c = deck[0];
        deck.RemoveAt(0);
        return c;
    }
}
