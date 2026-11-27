using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(SazanMotoru))]
public class SazanYemAvcisi : MonoBehaviour
{
    public enum AvDurumu { RadardaBekliyor, YemeSaldiriyor, OltayaYakalandi }
    [Header("Durum Bilgisi")]
    public AvDurumu durum = AvDurumu.RadardaBekliyor;

    [Header("📍 Fiziksel Referanslar")]
    public Transform agizNoktasi;

    [Header("🎣 Avlanma Ayarları")]
    public float gorusMesafesi = 2f;
    public float saldiriHizi = 3.5f;
    public float yutmaMesafesi = 0.15f;
    public string yemTagi = "Yem";

    [Header("⚖️ Oltada Fizik ve Ağırlık")]
    public float balikAgirligi = 15f;
    public float suDirenci = 3f;
    public float suDonusDirenci = 5f;
    public float havaSurtunmesi = 1f;

    private Transform hedefYem;
    private Rigidbody rb;
    private SazanMotoru motor;
    private SazanBeslenme beslenmeKodu;
    private FishingLine oltaKodu;
    private SpringJoint kancaEklemi;
    private Rigidbody oltaUcuProxyRb;

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        motor = GetComponent<SazanMotoru>();
        beslenmeKodu = GetComponent<SazanBeslenme>();
        oltaKodu = Object.FindFirstObjectByType<FishingLine>();
    }

    void Update()
    {
        if (durum == AvDurumu.OltayaYakalandi)
        {
            if (Input.GetKeyDown(KeyCode.R))
            {
                KancayiZorlaKopar();
                return;
            }

            if (kancaEklemi != null && oltaKodu != null)
            {
                kancaEklemi.maxDistance = oltaKodu.misinaUzunlugu;
            }

            if (transform.position.y < motor.suSeviyesi)
            {
                rb.linearDamping = suDirenci;
                rb.angularDamping = suDonusDirenci;
            }
            else
            {
                rb.linearDamping = 0.1f;
                rb.angularDamping = havaSurtunmesi;
            }
        }
    }

    void FixedUpdate()
    {
        if (transform.position.y > motor.suSeviyesi && durum != AvDurumu.OltayaYakalandi) return;

        switch (durum)
        {
            case AvDurumu.RadardaBekliyor: YemAramaRadari(); break;
            case AvDurumu.YemeSaldiriyor: YemeDogruFirla(); break;
            case AvDurumu.OltayaYakalandi: break;
        }
    }

    void YemAramaRadari()
    {
        if (oltaKodu == null) return;
        Collider[] etraftakiler = Physics.OverlapSphere(transform.position, gorusMesafesi);
        foreach (Collider obje in etraftakiler)
        {
            if (obje.CompareTag(yemTagi))
            {
                hedefYem = obje.transform;
                durum = AvDurumu.YemeSaldiriyor;
                motor.yemleniyorMu = true;
                if (beslenmeKodu != null) beslenmeKodu.enabled = false;
                break;
            }
        }
    }

    void YemeDogruFirla()
    {
        if (hedefYem == null || !hedefYem.gameObject.activeSelf)
        {
            AvlanmayiIptalEt();
            return;
        }

        Vector3 yemeGidenYon = (hedefYem.position - transform.position).normalized;
        Quaternion hedefRot = Quaternion.LookRotation(yemeGidenYon);
        rb.MoveRotation(Quaternion.Slerp(rb.rotation, hedefRot, 10f * Time.fixedDeltaTime));
        rb.linearVelocity = yemeGidenYon * saldiriHizi;

        Vector3 referansNoktasi = agizNoktasi != null ? agizNoktasi.position : transform.position;
        if (Vector3.Distance(referansNoktasi, hedefYem.position) <= yutmaMesafesi)
        {
            YemiYutVeKilitlen();
        }
    }

    void YemiYutVeKilitlen()
    {
        durum = AvDurumu.OltayaYakalandi;
        rb.linearVelocity = Vector3.zero;

        // 🎯 C TUŞU KAMERASI FİXİ: Yemi Destroy etmiyoruz! Hayalet yapıp balığın ağzına yapıştırıyoruz.
        if (hedefYem != null)
        {
            Collider yemCol = hedefYem.GetComponent<Collider>();
            if (yemCol != null) yemCol.enabled = false;
            MeshRenderer yemMesh = hedefYem.GetComponent<MeshRenderer>();
            if (yemMesh != null) yemMesh.enabled = false;

            Rigidbody yRb = hedefYem.GetComponent<Rigidbody>();
            if (yRb != null) { yRb.isKinematic = true; yRb.useGravity = false; }

            // Kamera yemi takip ettiği için, yemi ağzına koyarsak kamera artık balığı çeker!
            hedefYem.SetParent(agizNoktasi != null ? agizNoktasi : transform);
            hedefYem.localPosition = Vector3.zero;
        }

        if (oltaKodu != null)
        {
            oltaKodu.kancadaBalikVar = true;
            oltaKodu.gerginHedef = agizNoktasi != null ? agizNoktasi : transform;
        }

        rb.useGravity = true;
        rb.isKinematic = false;
        rb.mass = balikAgirligi;

        if (oltaKodu != null && oltaKodu.rodTip != null)
        {
            if (oltaUcuProxyRb == null)
            {
                GameObject proxy = new GameObject("OltaUcuKancasi");
                proxy.transform.position = oltaKodu.rodTip.position;
                proxy.transform.SetParent(oltaKodu.rodTip);
                oltaUcuProxyRb = proxy.AddComponent<Rigidbody>();
                oltaUcuProxyRb.isKinematic = true;
            }

            kancaEklemi = gameObject.AddComponent<SpringJoint>();
            kancaEklemi.connectedBody = oltaUcuProxyRb;
            kancaEklemi.autoConfigureConnectedAnchor = false;
            kancaEklemi.anchor = transform.InverseTransformPoint(agizNoktasi != null ? agizNoktasi.position : transform.position);
            kancaEklemi.connectedAnchor = Vector3.zero;
            kancaEklemi.spring = 500f;
            kancaEklemi.damper = 30f;
            kancaEklemi.minDistance = 0f;
            kancaEklemi.maxDistance = oltaKodu.misinaUzunlugu;
        }
    }

    void KancayiZorlaKopar()
    {
        AvlanmayiIptalEt();

        if (oltaKodu != null)
        {
            oltaKodu.kancadaBalikVar = false;
            // 🎯 R TUŞU FİXİ: Yemi hemen geri çağırma! B'ye basana kadar misina boş kalsın.
            oltaKodu.yemiGoster = false;
            oltaKodu.gerginHedef = null;
        }

        // 🎯 Artık balığı bıraktığımıza göre yemi yok edebiliriz (Kamera normale döner)
        if (hedefYem != null) Destroy(hedefYem.gameObject);

        rb.useGravity = true;
        rb.isKinematic = false;
        rb.linearDamping = 0.5f;
        rb.angularDamping = 0.5f;
    }

    public void AvlanmayiIptalEt()
    {
        durum = AvDurumu.RadardaBekliyor;
        if (kancaEklemi != null) Destroy(kancaEklemi);

        motor.yemleniyorMu = false;
        motor.BeslenmeyiBitir();
        if (beslenmeKodu != null) beslenmeKodu.enabled = true;
    }
}