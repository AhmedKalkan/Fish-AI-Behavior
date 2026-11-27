using UnityEngine;

public class ProsedurelYuzmeGorsel : MonoBehaviour
{
    public enum Eksen { X, Y, Z }

    [Header("Kemikler (Kafadan Kuyruğa)")]
    public Transform[] kemikler;
    public Transform ekstraKuyrukKemigi;

    [Header("Eksen Ayarı")]
    public Eksen bukulmeEkseni = Eksen.Z;

    [Header("🌍 Sudan Çıkma (Çırpınma)")]
    public float suSeviyesi = 9.83f;
    [Tooltip("Karadayken ne kadar sert sağa sola savrulsun?")]
    public float cirpinmaDalgaGenisligi = 45f;
    [Tooltip("Karadayken omurga ne kadar hızlı kriz geçirsin?")]
    public float cirpinmaHizi = 25f;
    [Tooltip("Dalganın vücuttaki gecikmesi (Düşük olursa odun gibi sert vurur)")]
    public float cirpinmaGecikmesi = 0.2f;

    [Header("Yüzme Animasyonu")]
    public float dalgaGenisligi = 20f;
    public float kemikGecikmesi = 1.2f;
    [Range(0f, 1f)] public float kuyrukUcuYumusatma = 0.8f;

    [Tooltip("Balık durgunken/yavaşken kuyruk çırpma hızı")]
    public float minKuyrukHizi = 5f;
    [Tooltip("Balık hızlandığında (Yeme fırladığında) ulaşacağı maksimum kuyruk çırpma hızı")]
    public float maxKuyrukHizi = 15f;

    public float omurgaEsnekligi = 2.5f;
    public bool bukulmeYonuTersMi = false;

    private Quaternion[] baslangicRotasyonlari;
    private Quaternion ekstraKemikBaslangicRotasyonu;

    private Rigidbody anaGovdeRB;
    private float zamanSayaci = 0f;
    private float oncekiYAcisi;
    private float aktifDonusHizi = 0f;

    // Sadece su içi ile su dışı arasındaki pat diye atlamayı önleyen 0-1 geçiş değeri
    private float cirpinmaGecisOrani = 0f;

    void Start()
    {
        anaGovdeRB = GetComponent<Rigidbody>();
        if (anaGovdeRB == null) anaGovdeRB = GetComponentInParent<Rigidbody>();

        baslangicRotasyonlari = new Quaternion[kemikler.Length];
        for (int i = 0; i < kemikler.Length; i++)
        {
            if (kemikler[i] != null)
                baslangicRotasyonlari[i] = kemikler[i].localRotation;
        }

        if (ekstraKuyrukKemigi != null)
            ekstraKemikBaslangicRotasyonu = ekstraKuyrukKemigi.localRotation;

        if (anaGovdeRB != null) oncekiYAcisi = anaGovdeRB.transform.eulerAngles.y;
    }

    void Update()
    {
        if (kemikler == null || kemikler.Length == 0) return;
        if (Time.deltaTime == 0) return;

        bool suAltindaMi = transform.position.y <= suSeviyesi;

        // Suda 0, dışarıda 1 olur; geçiş esnasında pat diye atlamamak için 0.25 saniyede kayar
        cirpinmaGecisOrani = Mathf.MoveTowards(cirpinmaGecisOrani, suAltindaMi ? 0f : 1f, 4f * Time.deltaTime);

        float mevcutYAcisi = anaGovdeRB.transform.eulerAngles.y;
        float saniyelikAcisalHiz = Mathf.DeltaAngle(oncekiYAcisi, mevcutYAcisi) / Time.deltaTime;
        oncekiYAcisi = mevcutYAcisi;
        aktifDonusHizi = Mathf.Lerp(aktifDonusHizi, saniyelikAcisalHiz, 5f * Time.deltaTime);

        float gercekHiz = anaGovdeRB != null ? anaGovdeRB.linearVelocity.magnitude : 0f;
        float hizCarpani = Mathf.Clamp01(gercekHiz / 4f);
        float yuzmeHizi = Mathf.Lerp(minKuyrukHizi, maxKuyrukHizi, hizCarpani);

        float aktifHiz = Mathf.Lerp(yuzmeHizi, cirpinmaHizi, cirpinmaGecisOrani);
        zamanSayaci += Time.deltaTime * aktifHiz;

        float donusBukulmesi = (aktifDonusHizi * omurgaEsnekligi * 0.015f) * (1f - cirpinmaGecisOrani);
        if (bukulmeYonuTersMi) donusBukulmesi = -donusBukulmesi;

        for (int i = 0; i < kemikler.Length; i++)
        {
            if (kemikler[i] == null) continue;

            float kuyrukCarpani = (i + 1f) / kemikler.Length;

            if (i == kemikler.Length - 1)
                kuyrukCarpani = Mathf.Lerp(kuyrukCarpani, kuyrukUcuYumusatma, 0.5f);

            // Su içi orijinal açı hesabı
            float suIciDalga = Mathf.Sin(zamanSayaci - (i * kemikGecikmesi)) * dalgaGenisligi * kuyrukCarpani;
            float bukulmeMiktari = donusBukulmesi * (i + 1f);
            float suIciNetAci = suIciDalga - bukulmeMiktari;

            // Su dışı orijinal açı hesabı
            float suDisiNetAci = Mathf.Sin(zamanSayaci - (i * cirpinmaGecikmesi)) * cirpinmaDalgaGenisligi * kuyrukCarpani;

            // Suda %100 suIciNetAci, dışarıda %100 suDisiNetAci, sınırda yumuşak geçiş
            float netAci = Mathf.Lerp(suIciNetAci, suDisiNetAci, cirpinmaGecisOrani);

            UygulaRotasyon(kemikler[i], baslangicRotasyonlari[i], netAci);

            if (i == kemikler.Length - 1 && ekstraKuyrukKemigi != null)
            {
                UygulaRotasyon(ekstraKuyrukKemigi, ekstraKemikBaslangicRotasyonu, netAci);
            }
        }
    }

    void UygulaRotasyon(Transform kemik, Quaternion baslangic, float aci)
    {
        Vector3 eulerEkleme = Vector3.zero;
        if (bukulmeEkseni == Eksen.X) eulerEkleme.x = aci;
        else if (bukulmeEkseni == Eksen.Y) eulerEkleme.y = aci;
        else eulerEkleme.z = aci;

        kemik.localRotation = baslangic * Quaternion.Euler(eulerEkleme);
    }
}