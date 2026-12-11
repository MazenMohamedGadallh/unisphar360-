# UniSphere CV model

A CV analyser trained in this repository. It does not call any external AI API.

- **Field classifier:** TF-IDF word and word-pair features with a calibrated linear SVM. It is trained on
  [resume-atlas](https://huggingface.co/datasets/ahmedheakl/resume-atlas) (MIT): about 12,000 real CVs in 43 fields.
  Accuracy on the 20% of CVs held out from training is in `artifacts/metrics.json`.
- **Field standard:** for every field, the terms that most CVs in that field mention and that set it apart from
  other fields (`artifacts/standards.json`). It is learned from the same data.
- **Score (0 to 100):**
  - Field terms covered: 40
  - How strongly the CV reads as the chosen field: 20
  - Sections: 20
  - Measurable results: 10
  - Contact details: 5
  - Length: 5

  Every point is explained in the response.

## Run

```powershell
python -m venv .venv
.venv\Scripts\pip install -r requirements.txt
# Download train.csv from the dataset into data\, then:
.venv\Scripts\python -m cvmodel.train
.\run.ps1          # serves http://localhost:8100
.venv\Scripts\python -m pytest -q
```

The app calls it at `CvModel:BaseUrl` (appsettings.json). Endpoints:

- `GET /health`
- `GET /fields`
- `POST /analyze {text, targetField?}`
