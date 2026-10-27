# MIDSS — Medical Imaging Diagnosis Support System

Platformă web multi-tenant pentru instituții medicale: gestionarea, vizualizarea și analiza asistată de AI a studiilor de imagistică DICOM, cu antrenarea modelelor prin Federated Learning, fără ca imaginile să părăsească instituția.

## Ce face

- **Studii DICOM separate pe instituții.** Fiecare instituție are propriul server PACS (Orthanc). Studiile se importă ca fișiere `.dcm` sau arhive `.zip`.
- **Vizualizare în browser** cu OHIF, printr-un proxy DICOMweb care dă acces doar la studiul deschis.
- **Analiză AI** a retinopatiei diabetice pe retinografii, în 5 clase: No DR, Mild, Moderate, Severe, Proliferative. Modelele ONNX rulează direct în procesul .NET, ca joburi în fundal, cu progres, rezultate și anulare.
- **Registru de modele:** încărcarea modelelor ONNX, cu clasele, preprocesarea și modalitatea țintă.
- **Federated Learning:** instituțiile antrenează local pe datele proprii și trimit doar ponderile la serverul de agregare (Flower). Modelul rezultat intră în registru și poate fi folosit la analiză.
- **Roluri și securitate:** SuperAdmin, Admin de instituție, Doctor, Tehnician; JWT cu refresh token rotativ; conturi create prin invitație pe e-mail.
- Interfață în engleză și română, cu temă luminoasă și întunecată.

## Arhitectură

Soluția .NET urmează Clean Architecture, cu patru proiecte:

| Proiect | Rol |
|---------|-----|
| `Midss.Core` | entitățile domeniului și interfețele serviciilor, fără dependențe de infrastructură |
| `Midss.Infrastructure` | EF Core (PostgreSQL), clientul Orthanc, inferența ONNX, stocarea modelelor în MinIO, e-mail, orchestrarea FL |
| `Midss.Api` | API REST ASP.NET Core, joburi Hangfire, autentificare și autorizare |
| `Midss.Web` | interfața Blazor Server (Radzen) |

Datele fiecărei instituții sunt izolate prin `InstitutionId` și filtre globale EF Core, iar imaginile stau fizic separat, în Orthanc-ul instituției.

## Tehnologii

.NET 10 · ASP.NET Core · Blazor Server · Radzen · EF Core · PostgreSQL · Hangfire · Orthanc · OHIF · fo-dicom · ImageSharp · ONNX Runtime · MinIO · Docker · Python · PyTorch · Flower · xUnit

## Structura repository-ului

```
src/Midss/           soluția .NET: Core, Infrastructure, Api, Web, Tests
infra/               infrastructura Docker: PostgreSQL, Orthanc ×3, OHIF, MinIO, gateway nginx
FederatedLearning/   serverul și clienții Flower
scripts/             antrenarea modelului, testarea ONNX, încărcarea datelor de test în Orthanc
models/, data/       locul modelelor și al datasetului (nu sunt incluse în Git)
docs/                documentația tehnică
```
