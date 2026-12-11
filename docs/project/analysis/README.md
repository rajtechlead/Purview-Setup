# Analysis exports

`pur.csv` is the owner's Sonar export. Drop the file in this folder with that exact name.

The file is a pipe-separated table with the header:

```
| Category | Severity | Status | File | LineRange | Rule | Description | Effort |
```

Do not edit the export by hand. Read the counts from the file:

```
python3 scripts/Compare-AnalysisRows.py docs/project/analysis/pur.csv
```

The script prints, for each rule, how many rows the export holds and whether the findings
page lists that rule as closed, open or missing. Use those numbers when you edit
`docs/project/sonar-findings-dec2026.md`, so a count on the page can be traced to the file.
