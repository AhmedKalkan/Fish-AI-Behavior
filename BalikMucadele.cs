using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(SazanYemAvcisi))]
[RequireComponent(typeof(SazanMotoru))]
public class BalikMucadele : MonoBehaviour
{
    public enum BalikKarakteri { DipBasanSazangiller, SuUstuAkrobatik }
    public enum MucadeleFazlari { Beklemede, IlkSok_Kortorpido, Fisekliyor, SagaSolaZikzak, YorulduBaygin }

    [Header("🐟 KARAKTER VE TÜR")]
    public BalikKarakteri karakter = BalikKarakteri.DipBasanSazangiller;
    public MucadeleFazlari mevcutDurum = MucadeleFazlari.Beklemede;

    [Header("⚖️ BALIK BOYUT, KİLO VE BASMA GÜCÜ")]
    [Tooltip("Modelin standart boyutu (Sazan: 0.23, Barbus: 0.10, Şiraz/İsrail: 0.12)")]
    public float referansScale = 0.23f;

    [Tooltip("Standart boyuttaki kilosu (Sazan: 3.5, Barbus: 1.5, Gümüş: 0.15)")]
    public float referansKilo = 3.5f;

    [Tooltip("Balığın basma ve kalama alma gücü (Sazan: 10, Barbus: 12, İsrail: 2.5, Gümüş: 0)")]
    public float kalamaGucu = 10f;

    [Header("📏 ZEKÂ VE MESAFE AYARLARI")]
    public float kiyiPanikMesafesi = 8f;
    public float derinSularMesafesi = 8f;

    [Header("🌍 SU FİZİĞİ VE HAVA SINIRI")]
    public float suSeviyesi = 9.83f;
    public float minZeminMesafe = 0.5f;

    [Header("💪 STAMİNA VE DİNLENME SİSTEMİ")]
    public float maxStamina = 100f;
    public float mevcutStamina;
    public float yorulmaHizi = 5f;
    public float dinlenmeHizi = 5f;

    [Header("🎣 AKSİYON GÜÇLERİ")]
    public float fisekGucu = 60f;
    public float sapmaGucu = 40f;
    public float yorgunYuzmeGucu = 6f;

    [Header("🦈 ÇIRPINMA (KAFA SALLAMA) SİSTEMİ")]
    public float cirpinmaHizi = 15f;
    public float cirpinmaSiddeti = 15f;

    private const float MAX_MISINA_ESNEME_PAYI = 0.08f;
    private const float KALAMA_ACMA_HIZI_CARPANI = 0.45f;
    private const float NORMAL_YUZME_KALAMA_ORANI = 0.45f;
    private const float NORMAL_YUZME_GUCU = 18f;
    private const float GUVENLI_SU_DERINLIGI = 0.75f;

    [HideInInspector] public float gercekKilo = 3.5f;
    [HideInInspector] public float anlikKalamaAlmaGucu = 10f;
    [HideInInspector] public float anlikOltaBukmeAgirligi = 1.0f;
    [HideInInspector] public bool suAnKalamaAliyorMu = false;
    [HideInInspector] public float anlikEtkiliCekisOrani = 1f;

    private Rigidbody rb;
    private SazanYemAvcisi avciKodu;
    private SazanMotoru motorKodu;
    private SazanBeslenme beslenmeKodu;
    private FishingLine misinaKodu;
    private Transform oltaUcu;
    private Transform agizNoktasi;

    private float aksiyonZamanlayici;
    private bool oltadaMi = false;
    private RigidbodyConstraints baslangicKisitlamalari;
    private Vector3 aktifKacisYonu;

    private float aktifCirpinmaSuresi = 0f;
    private float cirpinmaBeklemeSuresi = 0f;
    private float mevcutKafaSallama = 0f;

    private float yumusakDalisSiddeti = -0.2f;
    private float yumusakXAci = 0f;

    // 🎯 ARAF KONTROLÜ: Gövde suda ama kafa (agizNoktasi) sudan dışarı çıkmış mı?
    private bool araftaMi = false;

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        baslangicKisitlamalari = rb.constraints;

        avciKodu = GetComponent<SazanYemAvcisi>();
        motorKodu = GetComponent<SazanMotoru>();
        beslenmeKodu = GetComponent<SazanBeslenme>();

        agizNoktasi = Bul(transform, "AgizNoktasi");
        if (agizNoktasi == null) agizNoktasi = transform;

        mevcutStamina = maxStamina;
        aktifKacisYonu = transform.forward;

        BoyutVeGucHesapla();
    }

    public void BoyutVeGucHesapla()
    {
        float guvenliRef = Mathf.Max(0.001f, referansScale);
        float anlikBoyutCarpani = transform.localScale.x / guvenliRef;

        float boyOlcegi = Mathf.Pow(Mathf.Clamp(anlikBoyutCarpani, 0.15f, 3.5f), 1.4f);
        gercekKilo = referansKilo * boyOlcegi;

        float kiloFaktoru = Mathf.Pow(Mathf.Max(0.01f, gercekKilo) / 3.5f, 0.5f);
        anlikKalamaAlmaGucu = kalamaGucu * kiloFaktoru;

        float birlesikYuk = (kiloFaktoru * 0.5f) + ((anlikKalamaAlmaGucu / 10f) * 0.5f);
        anlikOltaBukmeAgirligi = Mathf.Max(0.05f, birlesikYuk);

        if (motorKodu != null) motorKodu.gercekKilo = gercekKilo;
    }

    Transform Bul(Transform parent, string isim)
    {
        if (parent.name == isim) return parent;
        foreach (Transform child in parent)
        {
            Transform bulundu = Bul(child, isim);
            if (bulundu != null) return bulundu;
        }
        return null;
    }

    void Update()
    {
        BoyutVeGucHesapla();

        if (avciKodu == null || avciKodu.durum != SazanYemAvcisi.AvDurumu.OltayaYakalandi)
        {
            if (oltadaMi) BaligiSerbestBirak();
            return;
        }

        if (!oltadaMi)
        {
            oltadaMi = true;
            mevcutStamina = maxStamina;
            mevcutDurum = MucadeleFazlari.IlkSok_Kortorpido;
            aksiyonZamanlayici = 2f;

            aktifCirpinmaSuresi = 1.5f;
            cirpinmaBeklemeSuresi = 0f;
            yumusakDalisSiddeti = -0.2f;
            yumusakXAci = 0f;
            araftaMi = false;

            if (motorKodu != null) motorKodu.enabled = false;
            if (beslenmeKodu != null) beslenmeKodu.enabled = false;
        }

        if (oltaUcu == null)
        {
            misinaKodu = Object.FindFirstObjectByType<FishingLine>();
            if (misinaKodu != null) oltaUcu = misinaKodu.rodTip;
        }

        bool aktifYuzuyor = (mevcutDurum == MucadeleFazlari.Fisekliyor ||
                             mevcutDurum == MucadeleFazlari.IlkSok_Kortorpido ||
                             mevcutDurum == MucadeleFazlari.SagaSolaZikzak);

        // 🎯 Araftayken de (kafası sudan çıktığında) ara ara kafa atabilmesi için sayaç çalışır
        if (aktifYuzuyor || araftaMi)
        {
            if (aktifCirpinmaSuresi > 0f)
            {
                aktifCirpinmaSuresi -= Time.deltaTime;
                if (aktifCirpinmaSuresi <= 0f) cirpinmaBeklemeSuresi = Random.Range(2f, 5f);
            }
            else
            {
                cirpinmaBeklemeSuresi -= Time.deltaTime;
                if (cirpinmaBeklemeSuresi <= 0f) aktifCirpinmaSuresi = Random.Range(0.5f, 1.2f);
            }
        }
        else
        {
            aktifCirpinmaSuresi = 0f;
        }

        if (mevcutDurum == MucadeleFazlari.YorulduBaygin || mevcutDurum == MucadeleFazlari.Beklemede)
        {
            mevcutStamina += dinlenmeHizi * Time.deltaTime;
            if (mevcutDurum == MucadeleFazlari.YorulduBaygin && mevcutStamina > maxStamina * 0.75f) ZekaKarariVer();
        }
        else
        {
            mevcutStamina -= yorulmaHizi * Time.deltaTime;
            if (mevcutStamina <= 0) mevcutDurum = MucadeleFazlari.YorulduBaygin;
        }

        aksiyonZamanlayici -= Time.deltaTime;
        if (aksiyonZamanlayici <= 0f && mevcutDurum != MucadeleFazlari.YorulduBaygin) ZekaKarariVer();
    }

    void FixedUpdate()
    {
        suAnKalamaAliyorMu = false;
        if (!oltadaMi || oltaUcu == null || misinaKodu == null) return;

        float gercekMesafe = Vector3.Distance(agizNoktasi.position, oltaUcu.position);
        bool misinaGergin = gercekMesafe >= (misinaKodu.misinaUzunlugu - 0.02f);
        Vector3 oltayaDogru = (oltaUcu.position - agizNoktasi.position).normalized;

        bool oyuncuSudanKaldiriyor = (misinaKodu.misinaUzunlugu <= 2.3f) ||
                                     (misinaGergin && oltayaDogru.y > 0.38f && anlikEtkiliCekisOrani > 0.35f);

        if (!oyuncuSudanKaldiriyor && transform.position.y > suSeviyesi - 0.12f)
        {
            if (rb.linearVelocity.y > 0f)
                rb.linearVelocity = new Vector3(rb.linearVelocity.x, Mathf.Lerp(rb.linearVelocity.y, -0.5f, 10f * Time.fixedDeltaTime), rb.linearVelocity.z);
        }

        bool suAltinda = transform.position.y < suSeviyesi;
        float derinlik = suSeviyesi - transform.position.y;

        // 🎯 ARAF TESPİTİ: Gövde su altında ama kafa (agizNoktasi) su seviyesinin üstünde!
        araftaMi = suAltinda && (agizNoktasi.position.y > suSeviyesi);

        SpringJoint kancaEklemi = GetComponent<SpringJoint>();

        float sikilik = misinaKodu.KalamaSikilikOrani;
        float makaraFrenDirenci = misinaKodu.AnlikMakaraFrenDirenci;

        float balikToplamDirenci = Mathf.Max(0.25f, (gercekKilo * 0.8f) + (anlikKalamaAlmaGucu * 0.5f));
        float baligiTutmaOrani = Mathf.Clamp01(makaraFrenDirenci / balikToplamDirenci);
        float balataKavrama = Mathf.Lerp(0.03f, 1.0f, Mathf.Pow(sikilik, 1.1f));

        anlikEtkiliCekisOrani = balataKavrama * baligiTutmaOrani;

        // ==============================================================================
        // 🎯 1. SUDAN ÇIKINCA (ORİJİNAL SARKAÇ FİZİĞİ)
        // ==============================================================================
        if (!suAltinda)
        {
            rb.useGravity = true;
            rb.linearDamping = Mathf.Lerp(rb.linearDamping, 0.5f, 3f * Time.fixedDeltaTime);
            rb.angularDamping = 2f;
            rb.constraints = RigidbodyConstraints.None;

            if (kancaEklemi != null) { kancaEklemi.spring = 0f; kancaEklemi.damper = 0f; }

            float kafaMesafesi = Vector3.Distance(agizNoktasi.position, oltaUcu.position);
            if (kafaMesafesi > misinaKodu.misinaUzunlugu)
            {
                float esnemePayi = kafaMesafesi - misinaKodu.misinaUzunlugu;

                float yukseklikOrani = Mathf.Clamp01(Mathf.Abs(derinlik) / 1.5f);
                float dinamikYayGucu = Mathf.Lerp(150f, 600f, yukseklikOrani);

                float cekimKuvveti = (dinamikYayGucu * esnemePayi) - (100f * Vector3.Dot(rb.linearVelocity, oltayaDogru));
                cekimKuvveti = Mathf.Max(0f, cekimKuvveti);

                rb.AddForceAtPosition(oltayaDogru * cekimKuvveti, agizNoktasi.position, ForceMode.Force);
            }

            float maxYukariHiz = Mathf.Max(3.5f, misinaKodu.sarmaHizi + 1.5f);
            rb.linearVelocity = new Vector3(rb.linearVelocity.x, Mathf.Clamp(rb.linearVelocity.y, -15f, maxYukariHiz), rb.linearVelocity.z);
            return;
        }

        // ==============================================================================
        // 🎯 2. SU ALTINDA MÜCADELE (VE ARAF NOKTASI KONTROLÜ)
        // ==============================================================================
        rb.useGravity = false;
        rb.linearDamping = araftaMi ? 3.5f : ((gercekMesafe < 1.5f) ? 2.2f : 1.2f);
        rb.angularDamping = 2.5f;
        rb.constraints = baslangicKisitlamalari;

        SualtiSurtunmesiUygula();

        if (kancaEklemi != null)
        {
            kancaEklemi.anchor = transform.InverseTransformPoint(agizNoktasi.position);
            kancaEklemi.maxDistance = misinaKodu.misinaUzunlugu;

            float bazSpring = (mevcutDurum == MucadeleFazlari.YorulduBaygin) ? 2f : 5f;
            kancaEklemi.spring = bazSpring * anlikEtkiliCekisOrani;
            kancaEklemi.damper = 8f * anlikEtkiliCekisOrani;
        }

        // 🎯 MEVZU BURASI: Balığın kafası sudan çıktıysa (araftaMi == true) kendi başına yönelemez ve ilerleyemez!
        // Ne zaman ki kafası tekrar suya girer (araftaMi == false), o zaman yüzme/aksiyon motorları çalışır.
        if (araftaMi)
        {
            // Kafa dışarıdayken sağa-sola kaymayı ve zıplamayı sönümle, kontrol tamamen oyuncuda olsun
            rb.linearVelocity = Vector3.Lerp(rb.linearVelocity, Vector3.zero, 6f * Time.fixedDeltaTime);
        }
        else
        {
            switch (mevcutDurum)
            {
                case MucadeleFazlari.IlkSok_Kortorpido: KortorpidoMekanigi(); break;
                case MucadeleFazlari.Fisekliyor: FiseklemeMekanigi(); break;
                case MucadeleFazlari.SagaSolaZikzak: ZikzakMekanigi(); break;
                case MucadeleFazlari.YorulduBaygin: TeslimOlmaMekanigi(); break;
                case MucadeleFazlari.Beklemede: DinlenmeMekanigi(); break;
            }
        }

        rb.linearVelocity = Vector3.ClampMagnitude(rb.linearVelocity, fisekGucu * 0.8f);

        if (misinaGergin)
        {
            // Sadece kafası suyun içindeyken (!araftaMi) basıp kalama alabilir
            if (!araftaMi)
            {
                float fazGucCarpani = 1.0f;
                if (mevcutDurum == MucadeleFazlari.IlkSok_Kortorpido) fazGucCarpani = 1.15f;
                else if (mevcutDurum == MucadeleFazlari.Fisekliyor) fazGucCarpani = 1.0f;
                else if (mevcutDurum == MucadeleFazlari.SagaSolaZikzak) fazGucCarpani = 0.85f;
                else if (mevcutDurum == MucadeleFazlari.Beklemede) fazGucCarpani = NORMAL_YUZME_KALAMA_ORANI;
                else if (mevcutDurum == MucadeleFazlari.YorulduBaygin) fazGucCarpani = 0.15f;

                float balikAnlikAsilmaGucu = anlikKalamaAlmaGucu * fazGucCarpani;
                float asilanFrenFarki = balikAnlikAsilmaGucu - makaraFrenDirenci;

                if (asilanFrenFarki > 0.01f && rb.linearVelocity.magnitude > 0.35f)
                {
                    suAnKalamaAliyorMu = true;
                    float kalamaAlmaHizi = asilanFrenFarki * KALAMA_ACMA_HIZI_CARPANI;
                    float acilacakPay = Mathf.Clamp(kalamaAlmaHizi, 0.15f, 8.0f);

                    misinaKodu.misinaUzunlugu += acilacakPay * Time.fixedDeltaTime;
                    if (misinaKodu.misinaUzunlugu > misinaKodu.maxMisinaUzunlugu)
                        misinaKodu.misinaUzunlugu = misinaKodu.maxMisinaUzunlugu;
                }
            }

            float fazlaMesafe = Mathf.Max(0f, gercekMesafe - misinaKodu.misinaUzunlugu);
            float yumusakAsilma = Mathf.Clamp(fazlaMesafe, 0f, 1.5f);
            float bazMakaraGucu = (mevcutDurum == MucadeleFazlari.YorulduBaygin || araftaMi) ? 15f : 8f;
            float makaraGucu = bazMakaraGucu * anlikEtkiliCekisOrani;

            float yuzeyFreni = 1f;
            if (!araftaMi && derinlik < 0.5f && derinlik > 0f && oltayaDogru.y < 0.65f)
                yuzeyFreni = Mathf.Lerp(0.2f, 1f, derinlik / 0.5f);

            rb.AddForce(oltayaDogru * (yumusakAsilma * makaraGucu * yuzeyFreni), ForceMode.Acceleration);
        }

        SmoothMisinaKilidiUygula(MAX_MISINA_ESNEME_PAYI);

        RotasyonVeDengeSistemi(misinaGergin);
    }

    void SmoothMisinaKilidiUygula(float izinVerilenEsneme)
    {
        Vector3 agizdanOltaya = oltaUcu.position - agizNoktasi.position;
        float anlikMesafe = agizdanOltaya.magnitude;
        float maxMesafeSiniri = misinaKodu.misinaUzunlugu + izinVerilenEsneme;

        if (anlikMesafe > maxMesafeSiniri && anlikMesafe > 0.001f)
        {
            Vector3 oltayaDogruYon = agizdanOltaya / anlikMesafe;
            Vector3 uzagaYon = -oltayaDogruYon;

            float disariHiz = Vector3.Dot(rb.linearVelocity, uzagaYon);
            if (disariHiz > 0f)
            {
                rb.linearVelocity -= uzagaYon * disariHiz;
            }

            float tasanMesafe = anlikMesafe - maxMesafeSiniri;
            float hedefCekimHizi = Mathf.Clamp(tasanMesafe * 14f, 0f, 12f);
            float mevcutCekimHizi = Vector3.Dot(rb.linearVelocity, oltayaDogruYon);

            if (mevcutCekimHizi < hedefCekimHizi)
            {
                rb.linearVelocity += oltayaDogruYon * (hedefCekimHizi - mevcutCekimHizi);
            }
        }
    }

    void SualtiSurtunmesiUygula()
    {
        if (rb.linearVelocity.sqrMagnitude > 0.1f)
        {
            Vector3 yanalHiz = transform.right * Vector3.Dot(rb.linearVelocity, transform.right);
            rb.linearVelocity -= yanalHiz * 5f * Time.fixedDeltaTime;
        }
    }

    void ZekaKarariVer()
    {
        float zar = Random.value;
        if (zar < 0.4f) { mevcutDurum = MucadeleFazlari.Fisekliyor; aksiyonZamanlayici = Random.Range(2f, 4f); }
        else if (zar < 0.8f) { mevcutDurum = MucadeleFazlari.SagaSolaZikzak; aksiyonZamanlayici = Random.Range(2f, 4f); }
        else { mevcutDurum = MucadeleFazlari.Beklemede; aksiyonZamanlayici = Random.Range(1.2f, 2.2f); }
    }

    float SuDerinligiOlc(Vector3 dunyaPozisyonu, out float zeminY, out Vector3 zeminNormal)
    {
        int mask = (motorKodu != null && motorKodu.zeminKatmani.value != 0)
                   ? motorKodu.zeminKatmani.value
                   : ~(LayerMask.GetMask("Player", "Water", "Ignore Raycast"));

        Vector3 lazerBaslangic = new Vector3(dunyaPozisyonu.x, suSeviyesi + 3f, dunyaPozisyonu.z);
        if (Physics.Raycast(lazerBaslangic, Vector3.down, out RaycastHit hit, 35f, mask, QueryTriggerInteraction.Ignore))
        {
            zeminY = hit.point.y;
            zeminNormal = hit.normal;
            return suSeviyesi - zeminY;
        }

        zeminY = suSeviyesi - 4f;
        zeminNormal = Vector3.up;
        return 4f;
    }

    Vector3 EnDerinSuYonunuBul(Vector3 mevcutYatayYon, Vector3 zeminNormal)
    {
        Vector3 oltadanUzak = (transform.position - oltaUcu.position);
        oltadanUzak.y = 0f;
        if (oltadanUzak.sqrMagnitude < 0.01f) oltadanUzak = transform.forward;
        oltadanUzak.Normalize();

        Vector3 egimAsagi = new Vector3(zeminNormal.x, 0f, zeminNormal.z);

        Vector3 golMerkeziYonu = oltadanUzak;
        if (motorKodu != null && motorKodu.suruYonetici != null)
        {
            Vector3 merkeze = motorKodu.suruYonetici.suruMerkezi - transform.position;
            merkeze.y = 0f;
            if (merkeze.sqrMagnitude > 0.1f) golMerkeziYonu = merkeze.normalized;
        }

        Vector3[] adayYonler = new Vector3[5]
        {
            oltadanUzak,
            golMerkeziYonu,
            Quaternion.Euler(0f, 55f, 0f) * oltadanUzak,
            Quaternion.Euler(0f, -55f, 0f) * oltadanUzak,
            (egimAsagi.sqrMagnitude > 0.005f) ? egimAsagi.normalized : -mevcutYatayYon
        };

        Vector3 enIyiYon = oltadanUzak;
        float enYuksekDerinlik = -99f;

        for (int i = 0; i < adayYonler.Length; i++)
        {
            Vector3 testNoktasi = transform.position + adayYonler[i] * 3.5f;
            float d = SuDerinligiOlc(testNoktasi, out _, out _);
            if (d > enYuksekDerinlik)
            {
                enYuksekDerinlik = d;
                enIyiYon = adayYonler[i];
            }
        }

        return enIyiYon.normalized;
    }

    void DerinlikVeZeminKontrolu(ref Vector3 hareketYonu)
    {
        Vector3 yatayYon = new Vector3(hareketYonu.x, 0f, hareketYonu.z);
        if (yatayYon.sqrMagnitude < 0.001f) yatayYon = transform.forward;
        yatayYon.Normalize();

        float mevcutSuDerinligi = SuDerinligiOlc(transform.position, out float mevcutZeminY, out Vector3 mevcutNormal);
        float ileriSuDerinligi = SuDerinligiOlc(transform.position + yatayYon * 2.8f, out _, out Vector3 ileriNormal);

        if (misinaKodu != null && misinaKodu.misinaUzunlugu > 2.0f)
        {
            if (ileriSuDerinligi < GUVENLI_SU_DERINLIGI || mevcutSuDerinligi < GUVENLI_SU_DERINLIGI)
            {
                Vector3 kullanilacakNormal = (ileriSuDerinligi < mevcutSuDerinligi) ? ileriNormal : mevcutNormal;
                Vector3 derineKacisYonu = EnDerinSuYonunuBul(yatayYon, kullanilacakNormal);

                float enKotuDerinlik = Mathf.Min(mevcutSuDerinligi, ileriSuDerinligi);
                float panikOrani = Mathf.InverseLerp(GUVENLI_SU_DERINLIGI + 0.25f, 0.25f, enKotuDerinlik);

                Vector3 yumusakYatay = Vector3.Slerp(yatayYon, derineKacisYonu, Mathf.Clamp01(panikOrani + 0.25f) * 6f * Time.fixedDeltaTime).normalized;
                yatayYon = yumusakYatay;
            }
        }

        float izinVerilenTavan = suSeviyesi - 0.22f;
        float idealYukseklikY = Mathf.Min(mevcutZeminY + 0.30f, izinVerilenTavan);

        float dikeyFark = idealYukseklikY - transform.position.y;
        float hedefDalisSiddeti = Mathf.Clamp(dikeyFark * 0.8f, -0.45f, 0.10f);

        float suUstuneMesafe = suSeviyesi - transform.position.y;
        if (suUstuneMesafe < 0.25f)
        {
            hedefDalisSiddeti = -0.35f;
        }

        yumusakDalisSiddeti = Mathf.Lerp(yumusakDalisSiddeti, hedefDalisSiddeti, 3.5f * Time.fixedDeltaTime);
        hareketYonu = new Vector3(yatayYon.x, yumusakDalisSiddeti, yatayYon.z).normalized;
    }

    void KortorpidoMekanigi()
    {
        Vector3 torpidoYonu = (transform.position - oltaUcu.position);
        torpidoYonu.y = 0;
        torpidoYonu.Normalize();

        DerinlikVeZeminKontrolu(ref torpidoYonu);
        rb.AddForce(torpidoYonu * (fisekGucu * 1.5f), ForceMode.Acceleration);
        aktifKacisYonu = torpidoYonu;
    }

    void FiseklemeMekanigi()
    {
        Vector3 oltayaDogru = (oltaUcu.position - transform.position);
        oltayaDogru.y = 0;
        oltayaDogru.Normalize();

        float oyuncuyaMesafe = Vector3.Distance(transform.position, oltaUcu.position);
        Vector3 kacisYonu;

        if (oyuncuyaMesafe < kiyiPanikMesafesi)
        {
            kacisYonu = -oltayaDogru;
        }
        else
        {
            Vector3 sagaKacis = Vector3.Cross(Vector3.up, oltayaDogru).normalized;
            Vector3 solaKacis = -sagaKacis;

            float sagDerinlik = SuDerinligiOlc(transform.position + sagaKacis * 3f, out _, out _);
            float solDerinlik = SuDerinligiOlc(transform.position + solaKacis * 3f, out _, out _);

            if (sagDerinlik < GUVENLI_SU_DERINLIGI && solDerinlik >= GUVENLI_SU_DERINLIGI)
                kacisYonu = solaKacis;
            else if (solDerinlik < GUVENLI_SU_DERINLIGI && sagDerinlik >= GUVENLI_SU_DERINLIGI)
                kacisYonu = sagaKacis;
            else
                kacisYonu = Vector3.Dot(transform.forward, sagaKacis) > 0 ? sagaKacis : solaKacis;
        }

        DerinlikVeZeminKontrolu(ref kacisYonu);
        rb.AddForce(kacisYonu * fisekGucu, ForceMode.Acceleration);
        aktifKacisYonu = kacisYonu;
    }

    void ZikzakMekanigi()
    {
        if (oltaUcu == null) return;

        Vector3 oltayaDogru = (oltaUcu.position - transform.position);
        oltayaDogru.y = 0;
        oltayaDogru.Normalize();

        Vector3 tegetYon = Vector3.Cross(Vector3.up, oltayaDogru).normalized;
        Vector3 zikzakYon = (Vector3.Dot(transform.forward, tegetYon) > 0) ? tegetYon : -tegetYon;

        float oyuncuyaMesafe = Vector3.Distance(transform.position, oltaUcu.position);
        float sapma = Mathf.Sin(Time.time * 4f) * (sapmaGucu * 0.5f);
        if (oyuncuyaMesafe < kiyiPanikMesafesi && sapma > 0f) sapma = -sapma * 0.5f;

        Vector3 sonYol = (zikzakYon * (fisekGucu * 0.5f)) + (oltayaDogru * sapma);

        DerinlikVeZeminKontrolu(ref sonYol);
        rb.AddForce(sonYol, ForceMode.Acceleration);
        aktifKacisYonu = sonYol;
    }

    void DinlenmeMekanigi()
    {
        Vector3 normalYuzmeYonu = aktifKacisYonu.sqrMagnitude > 0.01f ? aktifKacisYonu : (transform.position - oltaUcu.position).normalized;
        normalYuzmeYonu.y = 0f;
        if (normalYuzmeYonu.sqrMagnitude < 0.01f) normalYuzmeYonu = transform.forward;
        normalYuzmeYonu.Normalize();

        DerinlikVeZeminKontrolu(ref normalYuzmeYonu);
        rb.AddForce(normalYuzmeYonu * NORMAL_YUZME_GUCU, ForceMode.Acceleration);
        aktifKacisYonu = normalYuzmeYonu;
    }

    void TeslimOlmaMekanigi()
    {
        Vector3 suzulmeYonu = transform.forward;
        DerinlikVeZeminKontrolu(ref suzulmeYonu);
        rb.AddForce(suzulmeYonu * yorgunYuzmeGucu, ForceMode.Acceleration);
        aktifKacisYonu = suzulmeYonu;
    }

    void RotasyonVeDengeSistemi(bool misinaGergin)
    {
        bool aktifYuzuyor = (mevcutDurum == MucadeleFazlari.Fisekliyor ||
                             mevcutDurum == MucadeleFazlari.IlkSok_Kortorpido ||
                             mevcutDurum == MucadeleFazlari.SagaSolaZikzak);

        if (!aktifYuzuyor && !araftaMi && rb.linearVelocity.sqrMagnitude < 0.01f) return;

        Vector3 ileriYon;

        // 🎯 ARAFTAYKEN (Kafası sudan çıktığında): Kafasını başka yöne çeviremez, kontrol oyuncudadır (oltaya bakar)!
        if (araftaMi && oltaUcu != null)
        {
            ileriYon = (oltaUcu.position - transform.position).normalized;
        }
        else if (mevcutDurum == MucadeleFazlari.YorulduBaygin && misinaGergin && oltaUcu != null && anlikEtkiliCekisOrani > 0.35f)
        {
            Vector3 oltayaDogru = (oltaUcu.position - transform.position).normalized;
            ileriYon = Vector3.Lerp(rb.linearVelocity.normalized, oltayaDogru, 0.7f * anlikEtkiliCekisOrani).normalized;
        }
        else
        {
            ileriYon = aktifYuzuyor ? aktifKacisYonu : rb.linearVelocity.normalized;
        }

        if (ileriYon.sqrMagnitude < 0.001f) ileriYon = transform.forward;

        Quaternion hedefRot = Quaternion.LookRotation(ileriYon, Vector3.up);
        Vector3 euler = hedefRot.eulerAngles;

        float hedefXAci = euler.x > 180f ? euler.x - 360f : euler.x;
        float yAci = euler.y;
        float zAci = transform.eulerAngles.z > 180f ? transform.eulerAngles.z - 360f : transform.eulerAngles.z;

        if (araftaMi)
        {
            // Arafta (kafa dışarıda, kuyruk suda) dik durabilmesi için X açısını -85 dereceye kadar serbest bırak (Zıplamayı keser!)
            zAci = Mathf.Lerp(zAci, 0f, 6f * Time.fixedDeltaTime);
            rb.angularVelocity = Vector3.Lerp(rb.angularVelocity, Vector3.zero, 15f * Time.fixedDeltaTime);
            hedefXAci = Mathf.Clamp(hedefXAci, -85f, 25f);
        }
        else
        {
            float derinlik = suSeviyesi - transform.position.y;
            float yuzeyEtkisi = 0f;

            if (derinlik < 0.15f && derinlik > -1f) yuzeyEtkisi = Mathf.InverseLerp(0.15f, 0f, derinlik);

            if (yuzeyEtkisi > 0f)
            {
                float yatmaYonu = zAci >= 0 ? 1f : -1f;
                float hedefZ = 90f * yatmaYonu;
                zAci = Mathf.Lerp(zAci, hedefZ, yuzeyEtkisi * 4f * Time.fixedDeltaTime);

                float maxDalisAcisi = Mathf.Lerp(25f, 15f, yuzeyEtkisi);
                hedefXAci = Mathf.Clamp(hedefXAci, -25f, maxDalisAcisi);
            }
            else
            {
                if (aktifYuzuyor)
                {
                    zAci = Mathf.Lerp(zAci, 0f, 6f * Time.fixedDeltaTime);
                    rb.angularVelocity = Vector3.Lerp(rb.angularVelocity, Vector3.zero, 15f * Time.fixedDeltaTime);
                }

                zAci = Mathf.Clamp(zAci, -60f, 60f);
                hedefXAci = Mathf.Clamp(hedefXAci, -20f, 25f);
            }
        }

        yumusakXAci = Mathf.LerpAngle(yumusakXAci, hedefXAci, (araftaMi ? 6.0f : 3.0f) * Time.fixedDeltaTime);

        Quaternion anaHedefRot = Quaternion.Euler(yumusakXAci, yAci, zAci);
        float donusHizi = (aktifYuzuyor || araftaMi) ? 7f : 3f;
        Quaternion yumusakDonus = Quaternion.Slerp(rb.rotation, anaHedefRot, donusHizi * Time.fixedDeltaTime);

        // 🎯 Araftayken de ara ara kafa atmaya devam eder
        float hedefKafaSallama = 0f;
        if ((aktifYuzuyor || araftaMi) && aktifCirpinmaSuresi > 0f)
        {
            hedefKafaSallama = Mathf.Sin(Time.time * cirpinmaHizi) * cirpinmaSiddeti;
        }

        mevcutKafaSallama = Mathf.Lerp(mevcutKafaSallama, hedefKafaSallama, 10f * Time.fixedDeltaTime);
        yumusakDonus *= Quaternion.Euler(0f, mevcutKafaSallama, 0f);

        rb.MoveRotation(yumusakDonus);
    }

    public void BaligiSerbestBirak()
    {
        oltadaMi = false;
        suAnKalamaAliyorMu = false;
        araftaMi = false;
        mevcutDurum = MucadeleFazlari.Beklemede;

        rb.constraints = baslangicKisitlamalari;

        SpringJoint kilit = GetComponent<SpringJoint>();
        if (kilit != null) Destroy(kilit);

        if (motorKodu != null) motorKodu.enabled = true;
        if (beslenmeKodu != null) beslenmeKodu.enabled = true;
    }
}