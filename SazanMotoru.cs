using UnityEngine;
using System.Collections.Generic;

[RequireComponent(typeof(Rigidbody))]
public class SazanMotoru : MonoBehaviour
{
    [HideInInspector] public SazanSuruYonetici suruYonetici;
    [HideInInspector] public int balikIndex;
    [HideInInspector] public float gercekKilo = 1f;

    [Header("🚀 DITW2 AAA Hız Motoru")]
    public float hiz = 1.5f;
    public float ivme = 2f;
    [Tooltip("Balığın kafasını çevirme hızı. Sazan (tok): 3, İnce Uzun Balık (seri): 6-8")]
    public float donusHizi = 4f;

    [Header("🌍 Çevre ve Fizik")]
    public float suSeviyesi = 9.83f;

    [Header("Zemin Radarı ve Yükseklik")]
    public LayerMask zeminKatmani;
    public float minZeminMesafe = 0.15f;
    public float maxZeminMesafe = 0.50f;

    private float kisiselZeminMesafe;
    private float aktifZeminMesafe;

    [Header("Bıyık Sensörü ve Sınır Güvenliği")]
    public float sensorMesafesi = 3f;
    public float engeldenKacisGucu = 6f;
    [Tooltip("Karaya vurmayı önleyen, sınır dışına çıkıldığındaki dönüş şiddeti")]
    public float sinirdanDonusGucu = 8f;

    [Header("🫧 Manyetik Sabun Kayması (3D KAÇIŞ)")]
    public float sabunBalonuCapi = 0.6f;
    public float kaymaGucu = 5f;
    public LayerMask balikKatmani;

    [HideInInspector] public bool yemleniyorMu = false;

    private Rigidbody rb;
    private Vector3 yumusatilisHedefYon;
    private float perlinZamanX;
    private float perlinZamanZ;
    private Vector3 pruzsuzHiz;
    private float yumusakPitchAcisi = 0f;

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        rb.isKinematic = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        if (suruYonetici != null) hiz = Random.Range(suruYonetici.minHiz, suruYonetici.maxHiz);
        yumusatilisHedefYon = transform.forward;

        perlinZamanX = Random.Range(0f, 1000f);
        perlinZamanZ = Random.Range(0f, 1000f);

        kisiselZeminMesafe = Random.Range(minZeminMesafe, maxZeminMesafe);
        aktifZeminMesafe = kisiselZeminMesafe;
    }

    public void BeslenmeyiBitir()
    {
        yemleniyorMu = false;

        Vector3 yatayIleri = new Vector3(transform.forward.x, 0f, transform.forward.z).normalized;
        if (yatayIleri.magnitude > 0.1f) yumusatilisHedefYon = yatayIleri;
        else yumusatilisHedefYon = transform.forward;

        pruzsuzHiz = rb.linearVelocity;
        rb.angularVelocity = Vector3.zero;

        RaycastHit hit;
        if (Physics.Raycast(transform.position + Vector3.up * 2f, Vector3.down, out hit, 12f, zeminKatmani))
        {
            float suDerinligi = suSeviyesi - hit.point.y;
            aktifZeminMesafe = Mathf.Clamp(transform.position.y - hit.point.y, 0.08f, Mathf.Max(0.10f, suDerinligi - 0.12f));
        }
        else
        {
            aktifZeminMesafe = kisiselZeminMesafe;
        }
    }

    void FixedUpdate()
    {
        if (rb == null) return;

        if (transform.position.y > suSeviyesi)
        {
            rb.useGravity = true;
            rb.linearDamping = 0.2f;
            pruzsuzHiz = rb.linearVelocity;
            return;
        }
        else
        {
            rb.useGravity = false;
            rb.linearDamping = 1f;
        }

        if (yemleniyorMu) return;

        bool zeminBulundu = Physics.Raycast(transform.position + Vector3.up * 5f, Vector3.down, out RaycastHit zeminHit, 20f, zeminKatmani);
        float toplamSuDerinligi = zeminBulundu ? (suSeviyesi - zeminHit.point.y) : 3f;
        bool sigSudaMi = toplamSuDerinligi < (kisiselZeminMesafe + 0.20f);

        Vector3 suruZekasi = KendiSuruZekamiHesapla();
        Vector3 sinirZekasi = SinirKontrolu();
        Vector3 engelKacisi = BiyikSensoru();

        perlinZamanX += Time.fixedDeltaTime * 0.2f;
        perlinZamanZ += Time.fixedDeltaTime * 0.2f;
        float pX = Mathf.PerlinNoise(perlinZamanX, 0f) - 0.5f;
        float pZ = Mathf.PerlinNoise(0f, perlinZamanZ) - 0.5f;
        Vector3 pruzsuzRastgelelik = new Vector3(pX, 0f, pZ) * 0.4f;

        Vector3 hamHedef = transform.forward + suruZekasi + pruzsuzRastgelelik;

        if (zeminBulundu && toplamSuDerinligi < 0.65f)
        {
            Vector3 egimDerinYon = new Vector3(zeminHit.normal.x, 0f, zeminHit.normal.z);
            if (egimDerinYon.sqrMagnitude > 0.002f)
            {
                hamHedef = Vector3.Lerp(hamHedef, egimDerinYon.normalized * sinirdanDonusGucu, 0.65f);
            }
        }

        if (sinirZekasi.magnitude > 0.1f) hamHedef = sinirZekasi * sinirdanDonusGucu;
        if (engelKacisi.magnitude > 0.1f) hamHedef = Vector3.Lerp(hamHedef, engelKacisi * engeldenKacisGucu, 0.7f);

        hamHedef.y = 0f;
        if (hamHedef.magnitude > 0.01f) hamHedef.Normalize();
        else hamHedef = transform.forward;

        yumusatilisHedefYon = Vector3.Slerp(yumusatilisHedefYon, hamHedef, 1.5f * Time.fixedDeltaTime);

        float bakisAciFarki = Vector3.Dot(transform.forward, yumusatilisHedefYon);
        float yavaslamaCarpani = Mathf.Lerp(0.4f, 1f, (bakisAciFarki + 1f) / 2f);
        Vector3 hedefHiz = yumusatilisHedefYon * (hiz * yavaslamaCarpani);

        aktifZeminMesafe = Mathf.Lerp(aktifZeminMesafe, kisiselZeminMesafe, Time.fixedDeltaTime * 0.3f);

        if (zeminBulundu)
        {
            float organikSalinim = sigSudaMi ? 0f : (Mathf.Sin(Time.time * 0.5f + perlinZamanX) * 0.03f);

            float izinVerilenMaxYukseklik = Mathf.Max(0.06f, toplamSuDerinligi - 0.14f);
            float uyarlanmisZeminMesafesi = Mathf.Min(aktifZeminMesafe, izinVerilenMaxYukseklik);

            float hedefY = zeminHit.point.y + uyarlanmisZeminMesafesi + organikSalinim;
            hedefY = Mathf.Min(hedefY, suSeviyesi - 0.12f);

            float farkY = hedefY - transform.position.y;
            float maxYukariItme = sigSudaMi ? 0.05f : 0.45f;
            hedefHiz.y = Mathf.Clamp(farkY * 2.0f, -0.5f, maxYukariItme);
        }
        else
        {
            hedefHiz.y = (transform.position.y > suSeviyesi - 0.2f) ? -0.3f : 0f;
        }

        Collider[] etraftakiBaliklar = Physics.OverlapSphere(transform.position, sabunBalonuCapi, balikKatmani);
        Vector3 kaymaKuvveti = Vector3.zero;

        foreach (Collider diger in etraftakiBaliklar)
        {
            if (diger.gameObject != gameObject)
            {
                Vector3 fark = transform.position - diger.transform.position;
                float mesafe = fark.magnitude;
                if (mesafe > 0 && mesafe < sabunBalonuCapi)
                {
                    kaymaKuvveti += (fark.normalized * (sabunBalonuCapi - mesafe));
                }
            }
        }

        if (sigSudaMi && kaymaKuvveti.y > 0f) kaymaKuvveti.y = 0f;

        hedefHiz += kaymaKuvveti * kaymaGucu;

        pruzsuzHiz = Vector3.Lerp(pruzsuzHiz, hedefHiz, ivme * 0.8f * Time.fixedDeltaTime);
        rb.linearVelocity = pruzsuzHiz;

        SuyaTutunma();

        if (rb.linearVelocity.magnitude > 0.05f)
        {
            Vector3 bakisYonu = rb.linearVelocity.normalized;

            float ustBakmaSiniri = (sigSudaMi || transform.position.y > suSeviyesi - 0.25f) ? 0f : 0.12f;
            float hedefYonuY = Mathf.Clamp(bakisYonu.y, -0.35f, ustBakmaSiniri);

            yumusakPitchAcisi = Mathf.Lerp(yumusakPitchAcisi, hedefYonuY, 3f * Time.fixedDeltaTime);
            bakisYonu.y = yumusakPitchAcisi;

            if (bakisYonu.sqrMagnitude > 0.001f)
            {
                Quaternion hedefRotasyon = Quaternion.LookRotation(bakisYonu.normalized, Vector3.up);
                rb.angularVelocity = Vector3.zero;
                rb.MoveRotation(Quaternion.Slerp(rb.rotation, hedefRotasyon, donusHizi * Time.fixedDeltaTime));
            }
        }
    }

    void SuyaTutunma()
    {
        Vector3 lokalHiz = transform.InverseTransformDirection(rb.linearVelocity);
        lokalHiz.x = Mathf.Lerp(lokalHiz.x, 0f, 10f * Time.fixedDeltaTime);
        Vector3 duzeltilmisHiz = transform.TransformDirection(lokalHiz);
        pruzsuzHiz = duzeltilmisHiz;
        rb.linearVelocity = duzeltilmisHiz;
    }

    public Vector3 BiyikSensoru()
    {
        Vector3 kacisYonu = Vector3.zero;
        Vector3 ileri = transform.forward;
        Vector3 sagBiyik = Quaternion.Euler(0, 30, 0) * ileri;
        Vector3 solBiyik = Quaternion.Euler(0, -30, 0) * ileri;
        RaycastHit hit;

        if (Physics.Raycast(transform.position, ileri, out hit, sensorMesafesi, zeminKatmani)) if (hit.normal.y < 0.7f) kacisYonu += hit.normal;
        if (Physics.Raycast(transform.position, sagBiyik, out hit, sensorMesafesi * 0.8f, zeminKatmani)) if (hit.normal.y < 0.7f) kacisYonu += hit.normal;
        if (Physics.Raycast(transform.position, solBiyik, out hit, sensorMesafesi * 0.8f, zeminKatmani)) if (hit.normal.y < 0.7f) kacisYonu += hit.normal;

        if (kacisYonu != Vector3.zero) return new Vector3(kacisYonu.x, 0f, kacisYonu.z).normalized;
        return Vector3.zero;
    }

    public Vector3 KendiSuruZekamiHesapla()
    {
        if (suruYonetici == null) return Vector3.zero;
        List<Transform> komsular = suruYonetici.YakindakiBaliklariGetir(transform.position, balikIndex);
        if (komsular.Count == 0) return Vector3.zero;
        Vector3 ayrilma = Vector3.zero, hizalanma = Vector3.zero, birlesme = Vector3.zero;
        foreach (Transform komsu in komsular)
        {
            float mesafe = Vector3.Distance(transform.position, komsu.position);
            if (mesafe < suruYonetici.ayrimaMesafesi) ayrilma += (transform.position - komsu.position).normalized / (mesafe + 0.5f);
            hizalanma += komsu.forward; birlesme += komsu.position;
        }
        hizalanma /= komsular.Count; birlesme = (birlesme / komsular.Count) - transform.position;
        return (ayrilma.normalized * suruYonetici.ayrimaGucu) + (hizalanma.normalized * suruYonetici.hizalanmaGucu) + (birlesme.normalized * suruYonetici.birlesmeGucu);
    }

    public Vector3 SinirKontrolu()
    {
        if (suruYonetici == null) { if (Vector3.Distance(transform.position, Vector3.zero) > 40f) return (Vector3.zero - transform.position).normalized; return Vector3.zero; }
        Vector3 p = transform.position, m = suruYonetici.suruMerkezi, s = Vector3.zero;
        if (p.x > m.x + suruYonetici.alanGenislikX / 2f) s.x = -1; else if (p.x < m.x - suruYonetici.alanGenislikX / 2f) s.x = 1;
        if (p.z > m.z + suruYonetici.alanDerinlikZ / 2f) s.z = -1; else if (p.z < suruYonetici.kiyiSiniriZ + 0.5f) s.z = 1;
        return s.normalized;
    }
}