using UnityEngine;
using System.Collections.Generic;

public class SazanSuruYonetici : MonoBehaviour
{
    [Header("Sürü Ayarları")]
    public GameObject sazanPrefab;
    public int balikSayisi = 5;
    public Vector3 suruMerkezi;

    [Header("Sürü Kuralları (ZEKA)")]
    public float ayrimaMesafesi = 1.5f;
    public float gorusMesafesi = 4f;
    public float ayrimaGucu = 1.5f;
    public float hizalanmaGucu = 1f;
    public float birlesmeGucu = 0.5f;
    public float merkezeDonusGucu = 2f;

    [Header("Sürü Alanı")]
    public float alanGenislikX = 8f;
    public float alanDerinlikZ = 4f;
    public float alanYukseklikY = 0.5f;

    [Header("Hızlar")]
    public float minHiz = 1.5f;
    public float maxHiz = 3.0f;

    [Header("Zemin ve Kıyı Sınırları")]
    public float suSeviyesiY = 9.83f;
    public float kiyiSiniriZ = -6.9f;
    [Tooltip("Balıkların doğru yükseklikte doğması için zemini (Terrain) seçin.")]
    public LayerMask zeminKatmani;

    [HideInInspector] public List<Transform> sazanlar = new List<Transform>();

    void Start()
    {
        BaliklariOlustur();
    }

    void BaliklariOlustur()
    {
        Vector3 rastgeleSuruDogumMerkezi = suruMerkezi + new Vector3(
            Random.Range(-alanGenislikX / 2f, alanGenislikX / 2f),
            0f,
            Random.Range(-alanDerinlikZ / 2f, alanDerinlikZ / 2f)
        );

        float dogumYaricapi = 2.0f;

        for (int i = 0; i < balikSayisi; i++)
        {
            Vector3 rastgelePoz = rastgeleSuruDogumMerkezi + new Vector3(
                Random.Range(-dogumYaricapi, dogumYaricapi),
                0f,
                Random.Range(-dogumYaricapi, dogumYaricapi)
            );
            // Gökyüzünden değil, su seviyesinden (suSeviyesiY + 1f) aşağı lazer atılır
            Vector3 lazerBaslangic = new Vector3(rastgelePoz.x, suSeviyesiY + 1f, rastgelePoz.z);

            RaycastHit hit;
            if (Physics.Raycast(lazerBaslangic, Vector3.down, out hit, Mathf.Infinity, zeminKatmani))
            {
                // Tam 20 cm üstü
                rastgelePoz.y = hit.point.y + 0.20f;
            }

            GameObject yeniSazan = Instantiate(sazanPrefab, rastgelePoz, Quaternion.identity);
            yeniSazan.transform.parent = this.transform;
            yeniSazan.SetActive(true);

            SazanMotoru motor = yeniSazan.GetComponent<SazanMotoru>();
            if (motor == null) motor = yeniSazan.AddComponent<SazanMotoru>();

            motor.suruYonetici = this;
            motor.balikIndex = i;
            sazanlar.Add(yeniSazan.transform);
        }
    }

    public List<Transform> YakindakiBaliklariGetir(Vector3 pozisyon, int kendiIndex)
    {
        List<Transform> yakindakiler = new List<Transform>();
        for (int i = 0; i < sazanlar.Count; i++)
        {
            if (i != kendiIndex && Vector3.Distance(pozisyon, sazanlar[i].position) < gorusMesafesi)
                yakindakiler.Add(sazanlar[i]);
        }
        return yakindakiler;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.5f, 0f, 0.3f);
        Gizmos.DrawCube(suruMerkezi, new Vector3(alanGenislikX, alanYukseklikY, alanDerinlikZ));
    }
}