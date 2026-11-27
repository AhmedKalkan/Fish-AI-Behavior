using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(SazanMotoru))]
public class SazanBeslenme : MonoBehaviour
{
    public enum Durum { Beklemede, Daliyor, Yayiliyor, Toparlaniyor }
    [Header("Durum Bilgisi")]
    public Durum mevcutDurum = Durum.Beklemede;

    [Header("📍 Fiziksel Referanslar")]
    public Transform agizNoktasi;

    [Header("🍽️ Beslenme Ayarları")]
    public bool beslenmeAktif = true;
    public float minBeslenmeAraligi = 10f;
    public float maxBeslenmeAraligi = 30f;
    public float minYayilmaSuresi = 2f;
    public float maxYayilmaSuresi = 5f;

    [Header("Dalış ve Vakum Ayarları")]
    public float dalisAcisi = 40f;
    public float dibeYaklasmaMesafesi = 0.08f;
    public float kafaEgmeHizi = 20f;

    [Header("🐟 Doğal Süzme (Süpürge) Efektleri")]
    public float yalpalanmaAcisi = 10f;
    public float yalpalanmaHizi = 3f;

    private float zamanlayici;
    private float beslenmeBitisZamani;
    private float kilitliRotasyonY;
    private float organikKimlik;

    private Rigidbody rb;
    private SazanMotoru motor;

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        motor = GetComponent<SazanMotoru>();
        zamanlayici = Random.Range(minBeslenmeAraligi, maxBeslenmeAraligi);
        organikKimlik = Random.Range(0f, 1000f);
    }

    void FixedUpdate()
    {
        if (!beslenmeAktif) return;
        if (transform.position.y > motor.suSeviyesi) return;

        switch (mevcutDurum)
        {
            case Durum.Beklemede: BeklemeModu(); break;
            case Durum.Daliyor: DalisModu(); break;
            case Durum.Yayiliyor: YayilmaModu(); break;
            case Durum.Toparlaniyor: ToparlanmaModu(); break;
        }
    }

    void BeklemeModu()
    {
        zamanlayici -= Time.fixedDeltaTime;
        if (zamanlayici <= 0f)
        {
            RaycastHit hit;
            if (Physics.Raycast(transform.position, Vector3.down, out hit, 4f, motor.zeminKatmani))
            {
                motor.yemleniyorMu = true;
                kilitliRotasyonY = transform.eulerAngles.y;
                mevcutDurum = Durum.Daliyor;
            }
            else { zamanlayici = 2f; }
        }
    }

    void DalisModu()
    {
        Quaternion hedefRot = Quaternion.Euler(dalisAcisi, kilitliRotasyonY, 0f);
        rb.MoveRotation(Quaternion.RotateTowards(rb.rotation, hedefRot, kafaEgmeHizi * Time.fixedDeltaTime));

        rb.linearVelocity = transform.forward * motor.hiz;

        Vector3 radarNoktasi = agizNoktasi != null ? agizNoktasi.position : transform.position;
        RaycastHit hit;

        if (Physics.Raycast(radarNoktasi, Vector3.down, out hit, dibeYaklasmaMesafesi + 0.15f, motor.zeminKatmani))
        {
            mevcutDurum = Durum.Yayiliyor;
            beslenmeBitisZamani = Time.time + Random.Range(minYayilmaSuresi, maxYayilmaSuresi);
        }
    }

    void YayilmaModu()
    {
        float kafaYalpalanmasi = Mathf.Sin((Time.time + organikKimlik) * yalpalanmaHizi) * yalpalanmaAcisi;
        Quaternion hedefRot = Quaternion.Euler(dalisAcisi, kilitliRotasyonY + kafaYalpalanmasi, 0f);
        rb.MoveRotation(Quaternion.RotateTowards(rb.rotation, hedefRot, kafaEgmeHizi * Time.fixedDeltaTime));

        Vector3 yatayIleriYon = new Vector3(transform.forward.x, 0f, transform.forward.z).normalized;
        float vakumHizi = motor.hiz * Mathf.Lerp(0.2f, 0.4f, Mathf.PerlinNoise(Time.time * 2f, organikKimlik));
        Vector3 yeniHiz = yatayIleriYon * vakumHizi;

        Vector3 radarNoktasi = agizNoktasi != null ? agizNoktasi.position : transform.position;
        RaycastHit zeminHit;

        if (Physics.Raycast(radarNoktasi + Vector3.up * 0.5f, Vector3.down, out zeminHit, 1f, motor.zeminKatmani))
        {
            float idealY = zeminHit.point.y + dibeYaklasmaMesafesi;
            float farkY = idealY - radarNoktasi.y;
            yeniHiz.y = farkY * 3f;
        }

        rb.linearVelocity = Vector3.Lerp(rb.linearVelocity, yeniHiz, 5f * Time.fixedDeltaTime);

        bool yemekBitti = Time.time > beslenmeBitisZamani;
        bool duvaraGeldi = Physics.Raycast(transform.position, yatayIleriYon, 0.6f, motor.zeminKatmani);

        if (yemekBitti || duvaraGeldi)
        {
            mevcutDurum = Durum.Toparlaniyor;
        }
    }

    void ToparlanmaModu()
    {
        Quaternion hedefRot = Quaternion.Euler(0f, kilitliRotasyonY, 0f);
        rb.MoveRotation(Quaternion.RotateTowards(rb.rotation, hedefRot, kafaEgmeHizi * Time.fixedDeltaTime));

        Vector3 yatayIleriYon = new Vector3(transform.forward.x, 0f, transform.forward.z).normalized;
        Vector3 kalkisHizi = yatayIleriYon * motor.hiz;

        // Havalanırken usulca yukarı süzül
        kalkisHizi.y = motor.hiz * 0.3f;

        rb.linearVelocity = Vector3.Lerp(rb.linearVelocity, kalkisHizi, 2f * Time.fixedDeltaTime);

        if (Quaternion.Angle(rb.rotation, hedefRot) < 3f)
        {
            motor.BeslenmeyiBitir(); // 🎯 Parametreleri kaldırdık, ana motor yüksekliği kendisi anlayacak!

            zamanlayici = Random.Range(minBeslenmeAraligi, maxBeslenmeAraligi);
            mevcutDurum = Durum.Beklemede;
        }
    }
}