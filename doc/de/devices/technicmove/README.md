# LEGO Technic Move Hub

Der LEGO Technic Move Hub ist ein Bluetooth-LE-Hub mit drei Motoranschlüssen (A, B, C) und sechs Lichtausgängen.

![Technic Move](../../../../BrickController2/BrickController2/UI/Images/technicmove_image.png)

## Kanäle

Das Gerät stellt 9 Kanäle bereit:

| Kanäle | Zweck | Ausgabe | Unterstützte Typen |
|---|---|---|---|
| 1 - 2 | Anschlüsse A, B | -100 % bis +100 % | Motor, Schrittmotor (ohne PLAYVM) |
| 3 | Anschluss C (Motor oder Lenkservo) | -100 % bis +100 % | Motor (ohne PLAYVM), Servo, Schrittmotor (ohne PLAYVM) |
| 4 - 9 | Leuchten 1 - 6 | 0 % bis 100 % | Licht |

## Schrittmodus

Jeder Druck auf eine Controller-Taste oder voller Achsenwert (+100 % oder -100 %) dreht den Motor um den eingestellten **Schrittwinkel** (in der Kanaleinrichtung). Ein positiver Wert dreht den Motor vorwärts, ein negativer rückwärts. Wird die Eingabe auf vollem Wert gehalten, wird der Schritt nicht wiederholt. Die Eingabe muss zuerst in die Neutralstellung zurückkehren und dann erneut gedrückt werden, damit der nächste Schritt erfolgt.

## Erste Schritte

1. Schalte den Hub ein.
2. Öffne die Geräteliste und tippe auf ![](../../../icons/search.svg) **neue Geräte scannen**. Gefundene Geräte werden zur Liste hinzugefügt.
3. Verwende das Gerät in einer Kreation und weise seine Kanäle Steuerungsaktionen zu.

## PLAYVM-Modus

PLAYVM ist der Modus, der dem Verhalten der originalen LEGO-App entspricht.

Wenn der PLAYVM-Modus aktiviert ist, funktioniert Anschluss C als Lenkservo. Der virtuelle Kanal **AB** steuert die Anschlüsse A und B gemeinsam als Antriebsmotoren. Ist der Modus deaktiviert, funktionieren die Anschlüsse A, B und C als unabhängige Kanäle: Motor, Schrittmotor und an Anschluss C zusätzlich Servo.

## Einstellungen

- **PLAYVM-Modus**: Aktiviert das PLAYVM-Verhalten. Standardmäßig ist der Modus aktiviert.

## Siehe auch

- [Kanaleinrichtung](../../pages/channel-setup/README.md) (für Anschluss C im PLAYVM-Modus)
- [Geräte](../../pages/device-list/README.md)
- [Steuerungsaktion](../../pages/controller-action/README.md)
