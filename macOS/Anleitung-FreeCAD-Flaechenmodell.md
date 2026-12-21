# STEP-Datei in FreeCAD für ein Vierecknetz aufbereiten

Ziel: aus einem importierten Volumenkörper (nur STEP, kein Konstruktionsverlauf) ein Flächenmodell machen,
das PrePoMax mit Vierecken vernetzen kann. Die Anleitung ergänzt `Anleitung-Schalenmodell.md`: Dort steht
der Weg, der ohne Aufbereitung rechnet (Dreiecke über STL). Hier steht, wie man die Geometrie so weit
verbessert, dass der direkte Weg mit Vierecken möglich wird.

Die Menünamen sind englisch angegeben; je nach FreeCAD-Version und Sprache weichen sie leicht ab.

## Was man vorher wissen sollte

Am Fahrradrahmen (`Frame.stp`) gemessen, mit FreeCAD ohne Oberfläche:

- 792 Flächen, davon **580 Freiformflächen** (B-Splines), 83 Zylinder, 67 Ebenen.
- 154 Kanten unter 0,5 mm, 152 Flächen unter 10 mm², 51 Flächen unter 1 mm².
- **Refine shape verschmilzt keine einzige Fläche.** Es fasst nur Nachbarn zusammen, die auf derselben
  Ebene oder demselben Zylinder liegen; Freiformflächen bleiben getrennt.
- **Defeaturing** einzelner Kleinstflächen: von den ersten 5 wurden 2 entfernt, 3 blieben unverändert,
  je 10 Sekunden bis 2,5 Minuten. Die sechste lief länger als zehn Minuten.

Folgerung: FreeCAD räumt einen solchen Rahmen nicht automatisch auf. Was funktioniert, ist Handarbeit an
den Problemzonen – Ausfallenden, Tretlager, Rohrknoten – während die langen, glatten Rohrflächen bleiben,
wie sie sind. Die Schritte 3–7 sind am Rahmen nicht durchgespielt; sie beschreiben die Werkzeuge, die
FreeCAD dafür hat.

## Zielwerte

Nach dem Import in PrePoMax zeigt **Geometry → Analyze**:

| Größe | Rahmen jetzt | Ziel |
|---|---|---|
| Kanten unter 1 mm | über 150 | 0 |
| Flächen unter 10 mm² | 152 | 0 |
| Flächen mit mehr als vier Seiten | viele | so wenige wie möglich |

Die Faustregel dahinter: Keine zwei Linien dürfen enger beieinander liegen, als die Schale dick ist.

## Schritt für Schritt

### 1 Importieren

`File → Import`, die `.stp`-Datei. Arbeitsbereich **Part**.

Vor jedem größeren Schritt `File → Save As` unter neuem Namen: Die Flächenwerkzeuge lassen sich nicht
immer sauber zurücknehmen.

### 2 Kleindetails entfernen

1. Die Flächen eines Details in der 3D-Ansicht anklicken, Strg für mehrere. Bei einer Bohrung die Wand
   und den Boden, bei einer Rundung die ganze Rundungsfläche.
2. `Part → Create a copy → Defeaturing`.
3. Es entsteht ein neues Objekt; mit diesem weiterarbeiten, das alte ausblenden.

Immer nur ein Detail pro Durchgang. Passiert nichts oder kommt ein Fehler, das Detail überspringen – es
wird in Schritt 4 ersetzt.

### 3 In Einzelflächen zerlegen

1. Arbeitsbereich **Draft**, den Körper wählen.
2. `Modification → Downgrade`: Körper wird zur Hülle. Noch einmal `Downgrade`: Hülle wird zu einzelnen
   Flächen.
3. Die Stirnflächen an Tretlager, Steuerrohr und Sattelrohr löschen. Die Schale ist dort dann offen, wie
   der echte Rahmen.

### 4 Splitterbereiche neu aufbauen

Das ersetzt das „Zusammenführen“ von Flächen, das FreeCAD bei Freiformflächen nicht kann.

1. Die zerstückelten Flächen eines Bereichs löschen, sodass ein Loch mit sauberem Rand bleibt.
2. Arbeitsbereich **Surface**:
   - `Surface → Fill boundary curves`: für ein Loch mit genau drei oder vier Randkanten. Liefert die
     Flächen, auf denen ein regelmäßiges Vierecknetz entsteht. Wenn möglich diese Variante.
   - `Surface → Filling`: für unregelmäßige Löcher; die Randkanten der Reihe nach anklicken. Als
     Stützflächen die Nachbarflächen angeben, dann schließt die neue Fläche glatt an.

Das Loch lieber etwas größer schneiden, damit sein Rand aus wenigen, langen Kanten besteht.

### 5 Neue Linien ziehen

1. Arbeitsbereich **Part**, eine Bezugsebene anlegen (`Part → Create primitives → Plane` oder eine
   Datum-Ebene): durch die Rohrachse zum Längsteilen, quer zum Rohr kurz vor einem Rohrknoten.
2. Fläche und Ebene wählen, `Part → Split → Slice apart`.

Ein Rohr zerfällt so in zwei Halbschalen mit je vier Seiten. Die Rohrknoten bleiben als eigene, kleine
Bereiche übrig, in denen das Netz unregelmäßig sein darf.

### 6 Zusammensetzen

Alle Flächen wählen, `Part → Shape builder`, Typ **Shell from faces**, die Option **Sewing** anhaken.

Schlägt das fehl oder bleibt die Hülle in mehrere Teile zerfallen, liegt eine neue Fläche nicht exakt an
ihren Nachbarn an. Dann die Toleranz beim Sewing leicht erhöhen (0,05–0,1 mm) oder die Fläche in Schritt 4
mit den richtigen Randkanten neu erzeugen.

### 7 Prüfen und exportieren

- `Part → Check geometry`: keine Fehler.
- Nur die Hülle wählen, `File → Export` als `.step`.

### 8 In PrePoMax

- Importieren. Das Teil kommt direkt als Schale; „Convert Solid to Shell“ und der Umweg über STL entfallen.
- Ein Warnzeichen am Teil bedeutet freie Kanten: **Geometry → Analyze** zeigt, wo eine Naht offen ist.
- Meshing parameters: Elements per curvature 0,1, Second order an.
- Shell gmsh: Recombine algorithm Blossom. Auf vierseitigen Rohrflächen können die Transfinite-Optionen
  an bleiben; schlägt das Netz fehl, alle drei ausschalten.
- Elementtyp S8R, dann Lagenaufbau und Rechnung wie in `Anleitung-Schalenmodell.md`, Schritt 7 und 8.

## Wenn es schneller gehen muss

Der Weg in `Anleitung-Schalenmodell.md` rechnet den Rahmen ohne jede CAD-Nacharbeit, mit Dreiecken statt
Vierecken. Für einen ersten Lagenvergleich reicht das; die Aufbereitung lohnt sich, wenn das Modell über
viele Varianten hinweg benutzt werden soll.
