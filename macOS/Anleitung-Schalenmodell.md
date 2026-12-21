# Vom Volumenkörper zum Schalenmodell mit Lagenaufbau

Diese Anleitung beschreibt den Weg, der für den Fahrradrahmen (`Frame.stp`, 792 Flächen) von Anfang bis
Ende durchgelaufen ist: Import, Schale, Netz, Composite-Lagenaufbau, Lager, Last, Rechnung mit CalculiX.
Im Programm führt **Help → Shell Meshing Advisor** durch dieselben Schritte.

Geprüft ist, was unter „Geprüft“ steht. Was nicht funktioniert hat, steht am Ende – damit niemand
dieselben Umwege noch einmal geht.

## Kurzfassung

1. STEP importieren.
2. Kleine Details am Volumenkörper entfernen (Defeature), soweit es geht.
3. Volumenkörper in Schale umwandeln, mit Toleranz 0,5 mm reparieren.
4. Schale mit linearen Dreiecken vernetzen, Netz als STL exportieren.
5. STL als Geometrie importieren, Kanten nach Winkel (30°) suchen, Kleinstflächen (< 1 mm²) löschen.
6. Haut mit MMG vernetzen (Dreiecke 2. Ordnung, S6).
7. Material, Composite-Section, Materialorientierung, Lager, Lasten.
8. Rechnen. Nennt der Solver Elemente mit „nonpositive jacobian“: diese Elemente in einen Elementsatz,
   in ein Teil umwandeln, Teil löschen, neu rechnen.

## Warum der Umweg über STL

Ein Netz auf CAD-Flächen muss jede Linie des CAD einhalten. Der Rahmen hat viele schmale Splitterflächen;
zwischen ihren Linien entstehen Elemente mit 0,01–0,5 mm Kantenlänge. Eine 2 mm dicke Schale ist dort
dicker als das Element breit, und CalculiX bricht mit „nonpositive jacobian“ ab (278 Elemente beim
direkten Weg). Die STL-Haut kennt die CAD-Linien nicht mehr und bekommt nur dort neue Linien, wo sie
wirklich einen Knick hat: aus 711 Flächen werden 149.

Der Preis: Auf der STL-Haut gibt es bisher nur Dreiecke. Für einfache Teile mit wenigen, sauberen Flächen
bleibt der direkte Weg (Abschnitt „Direkter Weg“) der bessere, weil er Vierecke liefert.

## Schritt für Schritt

### 1 Importieren und ansehen

- **File → Import**: die `.stp`-Datei.
- **Geometry → Analyze**: zeigt kurze Kanten und kleine Flächen. Beim Rahmen: 152 Flächen unter 10 mm².

### 2 Details entfernen (optional)

- **Geometry → CAD Part → Defeature Solid**. Alle Flächen eines Details auswählen (Umschalt-Klick fügt
  hinzu); bei einem Sackloch auch den Boden.
- Immer nur ein Detail auf einmal. Mehrere zusammen dauern sehr lange oder schlagen fehl.
- Erwartung: Am Rahmen ließen sich 10 von 26 Details entfernen. Verschachtelte Bereiche wie die
  Ausfallenden schlagen fehl. Das ist kein Hindernis – die Schritte 5 und 8 fangen den Rest ab.

### 3 Schale erzeugen und reparieren

- **Geometry → CAD Part → Convert Solid to Shell**. Den Volumenkörper danach ausblenden.
- **Geometry → CAD Part → Repair**, Toleranz **0,5 mm**. Entfernt beim Rahmen 53 Splitterflächen.
- Nicht höher: Mit 1,5 mm oder 3 mm findet Gmsh keine geschlossenen Flächenränder mehr.

### 4 Dreiecksnetz und STL-Export

Zwei Mesh Setup Items auf dem Schalenteil (**Mesh → Mesh Setup Item → Create**):

| Item | Einstellung | Wert |
|---|---|---|
| Meshing parameters | Max. / min. Elementgröße | 6 mm / 1,5 mm |
| | Elements per curvature | **0,1** |
| | Second order | aus |
| Shell gmsh | Recombine algorithm | None |
| | Transfinite (alle drei) | aus |

„Elements per curvature“ ist entscheidend: Mit dem Standardwert scheitern alle Vernetzer an „Unable to
recover the edge“. Schlägt das Netz trotzdem fehl, die Größen auf 8 / 2 mm setzen.

Dann **Mesh → Create Mesh** und **File → Export → Mesh** als `.stl`.

### 5 STL-Haut vorbereiten

- Neues Modell (mm, t, s, °C), **File → Import**: die `.stl`-Datei.
- **Geometry → Stl Part → Find Model Edges by Angle**: 30°.
- **Geometry → Stl Part → Delete Part Faces**: alle Flächen unter etwa 1 mm² löschen (beim Rahmen 27).
  Das sind die Reste der Kleindetails. Erst durch das Löschen gilt die geschlossene Haut als Schale;
  vorher lehnen die Schalenvernetzer sie ab.

Die gelöschten Flächen hinterlassen Öffnungen von Bruchteilen eines Millimeters.

### 6 Vernetzen mit MMG

| Item | Einstellung | Wert |
|---|---|---|
| Meshing parameters | Max. / min. Elementgröße | 8 mm / 2 mm |
| | Elements per curvature | 0,1 |
| | Second order | an |
| Shell MMG | alles | Standard |

Ergebnis beim Rahmen: rund 30 000 Dreiecke (S6) in einer halben Minute. Andere Größen (5/2, 6/2,5, 8/3)
haben mehr Splitter erzeugt, nicht weniger.

### 7 Lagenaufbau, Lager, Lasten

- **Property → Material → Create**: orthotrop (Elastic, Engineering constants) und Dichte. Im Test:
  E1 135 000, E2 = E3 10 000 MPa, ν 0,3 / 0,3 / 0,4, G 5 000 / 5 000 / 3 500 MPa, Dichte 1,6e-9 t/mm³.
- **Property → Section → Create**, Typ Shell, **Composite**: eine Zeile je Lage mit Dicke, Material,
  Winkel. Im Test 0 / 45 / −45 / 90, je 0,25 mm, symmetrisch (8 Lagen, 2 mm). Offset 0.
- **Property → Material Orientation → Create**: legt fest, wohin der Winkel 0 zeigt.
- Schritt, Lager und Lasten wie gewohnt. Die Flächen der STL-Haut (Tretlager, Ausfallenden, Steuerrohr)
  lassen sich einzeln anklicken.

### 8 Rechnen und Splitterelemente entfernen

Bricht CalculiX mit „nonpositive jacobian in element N“ ab:

1. Die genannten Elementnummern notieren (Monitor-Fenster des Jobs).
2. **Model → Element set → Create**, Auswahl nach ID, die Nummern eintragen.
3. **Model → Element set → Convert to Part**.
4. Das neue Teil (`From_…`) mit **Model → Part → Delete** löschen.
5. Neu rechnen. Meldet der Solver weitere Elemente, wiederholen.

Beim Rahmen war es nach Schritt 5 und 6 genau ein Element am Tretlager; danach lief die Rechnung durch.

## Geprüft

Rahmen, 29 953 Elemente S6, 8 Lagen à 0,25 mm, Masse 1,30 kg. Ausfallenden fest, Steuerrohr in den
Verschiebungen gehalten, am Tretlager 2000 N nach unten und 500 N seitlich:

- CalculiX läuft durch (Status OK, ein Inkrement).
- Größte Verschiebung 1,02 mm, größte Vergleichsspannung 288 MPa (Einzelwert, globales System).

Nicht geprüft: lagenweise Spannungen, Vergleich mit einer Referenzlösung, Ergebnisdarstellung im
Programm (das Einlesen der 480 MB großen Ergebnisdatei wurde im Test nach 20 Minuten abgebrochen).

## Direkter Weg: Vierecke auf dem CAD-Modell

Schritte 1–3, dann

- **Fuse Faces** fasst nur Nachbarflächen zusammen, die auf derselben Fläche liegen (zwei Stücke einer
  Ebene oder eines Zylinders). Linien zwischen verschiedenen Freiformflächen bleiben im Teil – über sie
  hinweg vernetzt erst **Merge faces** (unten). **Split Face** zieht eine neue Linie, **Split Periodic
  Faces** schneidet Rohre der Länge nach auf.
- Meshing parameters mit Elements per curvature 0,1 und Second order an.
- Shell gmsh: Recombine algorithm **Blossom**, **Merge faces: Yes**. Elementtyp S8R.

### Merge faces: über Flächengrenzen hinweg vernetzen

Mesh → Mesh Setup Item → Shell Gmsh hat drei Felder:

| Feld | Wert | Bedeutung |
|---|---|---|
| Merge faces | Yes | Flächen, die glatt ineinander übergehen, werden als eine Fläche vernetzt |
| Merge angle | 20° | Linien mit größerem Knick zwischen den Flächen bleiben Netzkanten |
| Merge region size | 0 | größte Ausdehnung eines Bereichs; 0 = automatisch (36 × Max. Elementgröße) |

Die Linien innerhalb eines Bereichs tragen dann keine Knoten mehr: Splitterflächen und kurze Kanten des
CAD-Modells erzwingen keine schlechten Elemente. Die Transfinite-Optionen gibt es dabei nicht (ein
Bereich ist keine Fläche mit drei oder vier Seiten), Quad Dominant rechnet wie Blossom.

Gemessen am Rahmen mit 3.0.2 (709 Flächen, Elementgröße 6 / 1,5 mm, zweite Ordnung, Blossom, ohne Merge faces mit
Boundary layer **None**):

| | ohne | mit Merge faces |
|---|---|---|
| Netzflächen | 709 | 129 (617 Flächen in 38 Bereichen) |
| Vierecke / Dreiecke | 24 277 / 1 224 | 21 138 / 588 |
| schlechte Elemente (Höhe < 0,3 mm oder Winkel < 10° / > 170°) | 480 | 130 |
| Zeit (nebenher liefen andere Rechnungen) | 13 s | 40 s |

Ohne Merge faces unbedingt **Boundary layer: None** wählen: Die Voreinstellung Irregular von 3.0.2 legt Elementreihen
an den Flächenrändern und braucht am Rahmen 252 s statt 13 s, ohne dass das Netz besser wird (549 statt 480 schlechte
Elemente). Mit Merge faces wird sie nicht benutzt.

An einer Stelle am Ausfallende (−419,6 / 82,4 / 78) hängen im Netz mit Merge faces vier Elemente an einer 0,5 mm langen
Kante; diese Stelle vor der Rechnung ansehen.

Das Netz bleibt dicht (keine neuen freien Kanten), die Normalen sind einheitlich, zweite Ordnung (S8R)
funktioniert. Die Knoten eines Bereichs liegen auf der Hilfsvernetzung der Originalflächen, nicht exakt
auf der CAD-Fläche; im Vorversuch war die Abweichung bei 95 % der Knoten unter 0,04 mm, höchstens 0,4 mm.

Größere Bereiche sind nicht besser: Ohne Größenbegrenzung brauchte derselbe Rahmen vier Minuten und das
Netz wurde schlechter als ohne Merge faces. Wo eine Linie bleiben soll (Lagengrenze, Lasteinleitung),
gibt man ihr eine lokale Netzgröße – solche Kanten fasst Merge faces nie zusammen.

### Eine einzelne Kante gezielt teilen

Mesh → Mesh Setup Item → **Local Mesh Size**, Kante(n) anklicken, dann entweder

- Defined by **Number of elements**: die Kante wird in genau so viele Elemente geteilt, oder
- Defined by **Element size**: Kantenlänge der Elemente an dieser Kante, z. B. 2 mm.

Die Elementgröße darf nicht unter der Mindestgröße der Meshing parameters liegen (für 1 mm also dort Min
size auf 1 oder kleiner setzen), sonst bricht das Vernetzen mit einer Meldung ab, die Kante und Werte
nennt. **Mesh → Preview Edge Mesh** zeigt das Ergebnis am Teil, bevor das Netz erzeugt wird; nach jeder
Änderung erneut aufrufen. Im Test: längste Kante des Rahmens (398 mm) auf 2 mm gesetzt → Knotenabstand
dort 2,0 mm.

Transfinite-Gitter (ohne Merge faces) lohnen sich nur auf Flächen mit drei oder vier Seiten.

## Was nicht funktioniert hat

| Versuch | Ergebnis |
|---|---|
| Standard-Krümmungsverfeinerung | Gmsh, Netgen: „Unable to recover the edge“ |
| Repair mit 1,5 oder 3 mm | Gmsh: „1D mesh … not forming a closed loop“ |
| Gmsh-Vierecke auf der STL-Haut | „Wrong topology of boundary mesh for parametrization“ |
| Blossom Full Quad | „not ready yet for periodic surfaces“ |
| QuadWild | auf dem Mac nicht vorhanden |
| Remesh Elements um die Splitter | Splitter bleiben, eher mehr |
| MMG ohne Modellkanten | mehr umgestülpte Elemente, keine Einzelflächen mehr für Lager |
| Knoten vor dem STL-Export verschmelzen | mehr umgestülpte Elemente |
| Dünnere Schale (0,4 mm) auf dem CAD-Netz | 41 statt 278 umgestülpte Elemente, läuft nicht |

## Offen

- Vierecknetz für den Rahmen: Mit Merge faces bleiben 167 schlechte Elemente, vor allem an den
  Ausfallenden; eine Rechnung auf diesem Netz steht noch aus. Der sauberste Weg bleibt ein Flächenmodell
  aus dem CAD (in Fusion: Außenhaut als Flächenkörper, Kleindetails dort entfernt).
- Materialorientierung je Rohr entlang der Rohrachse. Eine globale Achse reicht für einen Funktionstest,
  nicht für eine Lagenoptimierung.
- Lagenweise Auswertung der Spannungen.

## Dasselbe als Skript

Die Schritte lassen sich mit der Python-API abspielen (`PrePoMax.com --script …`). Die wichtigen Aufrufe:

```python
parts = pmx.model.geometry.parts
parts.convert_solid_to_shell('Solid_part-1')
parts.repair('Shell_part-1', tolerance=0.5)

items = pmx.model.mesh.setup_items
items.add_meshing_parameters('MP', sel, max_size=6, min_size=1.5, elements_per_curve=0.1, second_order=False)
items.add_shell_gmsh('G', sel, transfinite_three_sided='No', transfinite_four_sided=False,
                     transfinite_submapped=False, algorithm_recombine='None')
pmx.model.mesh.generate('Shell_part-1')
pmx.export_mesh('Shell_part-1', 'skin.stl')

# neues Modell
pmx.import_file('skin.stl')
parts.find_edges_by_angle(name, 30)
parts.delete_stl_faces(selection_of_faces_below_1_mm2)
items.add_meshing_parameters('MP', sel, max_size=8, min_size=2, elements_per_curve=0.1)
items.add_shell_mmg('M', sel)
pmx.model.mesh.generate(name)

pmx.model.sections.add_composite_shell('Layup', part_selection,
    [[0.25, 'CFRP_UD', 0], [0.25, 'CFRP_UD', 45], [0.25, 'CFRP_UD', -45], [0.25, 'CFRP_UD', 90]],
    offset=0, symmetric=True)

# Splitterelemente, die der Solver nennt
pmx.model.element_sets.add('Bad', pmx.create.selection_by_ids('femodel', 'elements', 'elements', [277]))
pmx.model.element_sets.convert_to_mesh_parts('Bad')
pmx.model.parts.remove('From_Bad')
```
