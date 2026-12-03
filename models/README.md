# models/

Fișierele de model (`*.pth`, `*.onnx`) **nu** sunt în Git: sunt mari (checkpoint-ul `.pth` ~131 MB, exportul `.onnx` ~43 MB) și sunt ignorate prin `.gitignore`.

În repository rămâne doar `training_report.json`: raportul antrenării centralizate (epoci, acuratețe de validare, loss, matrice de confuzie, istoric pe epoci).

## Cum obții modelul

### Modelul centralizat (ResNet-18, APTOS 2019, 5 clase)

1. Descarcă datasetul conform `data/README.md`.
2. Antrenează și exportă cu `scripts/train_retinopathy.py` — pașii detaliați sunt în `scripts/TRAINING_GUIDE.md` și `scripts/QUICK_START.md`.
3. Rezultatul: `models/retinopathy_best.pth` (checkpoint PyTorch) și `models/retinopathy_pretrained_v1.onnx`.
4. Încarcă `.onnx` din aplicație: **Modele AI → Încarcă Model Nou**. Aplicația îl stochează în MinIO, nu în acest folder.

Verificare locală, în afara aplicației: `scripts/test_onnx_model.py`.

### Modelele federate

Rezultă dintr-o sesiune de Federated Learning (vezi `FederatedLearning/RUNBOOK.md`). La final, modelul agregat este exportat în ONNX și poate fi activat pentru inferență direct din pagina sesiunii.

### Varianta pre-antrenată (fără antrenare)

Exportul `.onnx` folosit în articol e atașat release-ului [`model-v1`](https://github.com/Kurisssu/MIDSS/releases/tag/model-v1) (42,6 MB, ResNet-18, acuratețe de validare 84,4%). Din rădăcina repository-ului:

```powershell
Invoke-WebRequest https://github.com/Kurisssu/MIDSS/releases/download/model-v1/retinopathy_pretrained_v1.onnx -OutFile models\retinopathy_pretrained_v1.onnx
(Get-FileHash models\retinopathy_pretrained_v1.onnx -Algorithm SHA256).Hash
# trebuie să fie 264F55CF75AF763CB61285F5D94A07680E451A5FF07E3E123DEDF5712701EA0D
```

Apoi încarcă-l din aplicație, ca la pasul 4 de mai sus.
