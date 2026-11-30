using UnityEngine;

// Tek bir oyun kartının verisi (MonoBehaviour değil, sadece veri tutar)
[System.Serializable]
public class Card
{
    public string name;   // Kartın ismi, örn: "A_Hearts"
    public int value;     // Kart değeri: 2-10, J/Q/K = 10, A = 11 (gerekirse 1 sayılır)
    public Sprite sprite; // Kartın görseli

    public bool IsAce => value == 11;
}
