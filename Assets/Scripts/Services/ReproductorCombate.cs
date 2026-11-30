using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using TMPro;
using Unity.Services.Authentication;
using Unity.Services.CloudCode;
using Unity.Services.CloudSave;
using Unity.Services.CloudSave.Models.Data.Player;
using UnityEngine;
using UnityEngine.UI;

namespace Cloud2026.Services
{
    public sealed class ReproductorCombate : MonoBehaviour
    {
        private GameObject ventana;
        private TMP_FontAsset fuente;
        private TMP_Text salida;
        private TMP_Text estadoEquipo;
        private UGSEconomiaService economia;
        private Resultado previo;
        private string jugadorPrevio;
        private readonly List<string> equipo = new();
        private Transform opciones;
        private bool ocupado;

        public event Action<Accion> AccionReproducida;
        public event Action<bool> CombateTerminado;

        public void Configurar(TMP_Text origen, UGSEconomiaService servicio)
        {
            fuente = origen.font;
            economia = servicio;
            Boton(origen.transform.parent, "Combate de práctica", Abrir).transform.SetSiblingIndex(1);
            var canvas = origen.GetComponentInParent<Canvas>(true);
            ventana = new GameObject("Combate de práctica", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)ventana.transform;
            rect.SetParent(canvas.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            ventana.GetComponent<Image>().color = new Color32(16, 24, 39, 255);

            var contenido = new GameObject("Panel", typeof(RectTransform), typeof(VerticalLayoutGroup));
            var panel = (RectTransform)contenido.transform;
            panel.SetParent(rect, false);
            panel.anchorMin = new Vector2(.12f, .06f);
            panel.anchorMax = new Vector2(.88f, .94f);
            panel.offsetMin = panel.offsetMax = Vector2.zero;
            var layout = contenido.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 7;
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = true;

            Texto(panel, "Combate de práctica", 34);
            estadoEquipo = Texto(panel, "Equipo", 23);
            opciones = Fila(panel);
            var rivales = Fila(panel);
            Boton(rivales, "Bandidos", () => _ = PelearAsync("bandidos"));
            Boton(rivales, "Cazadores", () => _ = PelearAsync("cazadores"));
            Boton(rivales, "Guardia real", () => _ = PelearAsync("guardia_real"));
            salida = Texto(panel, "Elige hasta tres héroes y un rival.", 23);
            var controles = Fila(panel);
            Boton(controles, "Repetir último", () => _ = EjecutarAsync(null));
            Boton(controles, "Volver", () => { if (!ocupado) ventana.SetActive(false); });
            ventana.SetActive(false);
        }

        private async void Abrir()
        {
            ventana.SetActive(true);
            if (ocupado)
                return;

            equipo.Clear();
            estadoEquipo.text = "Equipo vacío";
            foreach (Transform opcion in opciones)
            {
                opcion.gameObject.SetActive(false);
                Destroy(opcion.gameObject);
            }
            ocupado = true;
            salida.text = "Cargando inventario…";
            try
            {
                var datos = await CloudSaveService.Instance.Data.Player.LoadAsync(new HashSet<string> { "inventario" },
                    new LoadOptions(new ProtectedReadAccessClassOptions()));
                var heroes = datos.TryGetValue("inventario", out var item)
                    ? item.Value.GetAs<InventarioJugador>().heroes : new List<string>();
                foreach (var heroe in heroes.Distinct())
                {
                    Boton(opciones, Nombre(heroe), () =>
                    {
                        if (ocupado) return;
                        if (!equipo.Remove(heroe) && equipo.Count < 3) equipo.Add(heroe);
                        estadoEquipo.text = equipo.Count == 0 ? "Equipo vacío" : string.Join(" · ", equipo.Select(Nombre));
                    });
                }
                salida.text = heroes.Count > 0 ? "Elige hasta tres héroes y un rival." : "Compra un héroe antes de combatir.";
            }
            catch (Exception ex)
            {
                salida.text = $"No se pudo leer el inventario protegido. {ex.Message}";
            }
            finally { ocupado = false; }
        }

        public Task PelearAsync(string idRival) => EjecutarAsync(idRival);

        private async Task EjecutarAsync(string idRival)
        {
            if (ocupado) return;
            if (!AuthenticationService.Instance.IsSignedIn)
            {
                salida.text = "Inicia sesión para combatir.";
                return;
            }

            ocupado = true;
            bool reproduciendo = false;
            var jugador = AuthenticationService.Instance.PlayerId;
            salida.text = "Consultando Cloud Code…";
            try
            {
                var argumentos = idRival == null ? null : new Dictionary<string, object>
                {
                    ["equipo"] = equipo.ToArray(),
                    ["idRival"] = idRival
                };
                var resultado = await CloudCodeService.Instance.CallModuleEndpointAsync<Resultado>(
                    "Tienda", idRival == null ? "RepetirCombate" : "ResolverCombate", argumentos);
                if (AuthenticationService.Instance.PlayerId != jugador)
                    return;
                if (!resultado.exito)
                {
                    salida.text = resultado.mensaje;
                    Debug.Log($"[Lab 8] {resultado.mensaje}");
                    return;
                }

                var determinismo = resultado.repeticion && previo != null && jugadorPrevio == jugador
                    ? (MismoBattleLog(previo, resultado) ? " | battle log idéntico" : " | battle log distinto") : "";
                if (!resultado.repeticion && economia != null)
                {
                    previo = resultado;
                    jugadorPrevio = jugador;
                    await economia.CargarEconomia();
                }
                Debug.Log($"[Lab 8] {resultado.mensaje} | {resultado.idRival} | semilla {resultado.semilla} | {resultado.battleLog.Count} acciones{determinismo}");
                StartCoroutine(Reproducir(resultado, determinismo));
                reproduciendo = true;
                return;
            }
            catch (Exception ex)
            {
                salida.text = $"No se pudo obtener el combate. {ex.Message}";
            }
            finally
            {
                if (!reproduciendo) ocupado = false;
            }
        }

        private IEnumerator Reproducir(Resultado r, string determinismo)
        {
            int[] propio = r.equipoPropio.Select(u => u.vida).ToArray();
            int[] rival = r.equipoRival.Select(u => u.vida).ToArray();
            salida.text = Barras(r, propio, rival);
            yield return new WaitForSecondsRealtime(.6f);
            foreach (var accion in r.battleLog)
            {
                (accion.atacantePropio ? rival : propio)[accion.indiceObjetivo] = accion.vidaRestante;
                salida.text = Barras(r, propio, rival) +
                    $"\nTurno {accion.turno} · {Nombre(accion.atacante)} → {Nombre(accion.objetivo)} · {accion.dano} de daño";
                AccionReproducida?.Invoke(accion);
                yield return new WaitForSecondsRealtime(.6f);
            }
            salida.text = Barras(r, propio, rival) + $"\n{r.mensaje} · Semilla {r.semilla}" +
                (r.repeticion ? $"\nRepetición{determinismo}" : $"\nPremio: {r.premio} ORO · Saldo: {r.saldo} ORO");
            ocupado = false;
            CombateTerminado?.Invoke(r.victoria);
        }

        public static bool MismoBattleLog(Resultado a, Resultado b)
        {
            if (a.semilla != b.semilla || a.victoria != b.victoria || a.battleLog.Count != b.battleLog.Count)
                return false;
            return a.battleLog.Zip(b.battleLog, (x, y) => x.turno == y.turno && x.atacante == y.atacante &&
                x.objetivo == y.objetivo && x.atacantePropio == y.atacantePropio && x.indiceAtacante == y.indiceAtacante &&
                x.indiceObjetivo == y.indiceObjetivo && x.dano == y.dano && x.vidaRestante == y.vidaRestante).All(igual => igual);
        }

        private static string Barras(Resultado r, int[] propio, int[] rival) =>
            "Tu equipo\n" + Equipo(r.equipoPropio, propio) + "\nRival\n" + Equipo(r.equipoRival, rival);

        private static string Equipo(List<Unidad> unidades, int[] vidas) =>
            string.Join("\n", unidades.Select((u, i) =>
            {
                int llenos = Mathf.CeilToInt(10f * vidas[i] / u.vida);
                return $"{Nombre(u.id)}  {new string('#', llenos)}{new string('-', 10 - llenos)}  {vidas[i]}/{u.vida}";
            }));

        private static string Nombre(string id) => id.Replace("HEROE_", "").Replace('_', ' ');

        private static Transform Fila(Transform parent)
        {
            var fila = new GameObject("Opciones", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            fila.transform.SetParent(parent, false);
            var layout = fila.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 8;
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            return fila.transform;
        }

        private TMP_Text Texto(Transform parent, string texto, int tamano)
        {
            var nodo = new GameObject("Texto", typeof(RectTransform), typeof(TextMeshProUGUI));
            nodo.transform.SetParent(parent, false);
            var tmp = nodo.GetComponent<TextMeshProUGUI>();
            tmp.font = fuente;
            tmp.fontSize = tamano;
            tmp.text = texto;
            tmp.raycastTarget = false;
            return tmp;
        }

        private GameObject Boton(Transform parent, string titulo, Action pulsar)
        {
            var nodo = new GameObject(titulo, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            nodo.transform.SetParent(parent, false);
            var layout = nodo.GetComponent<LayoutElement>();
            layout.minHeight = layout.preferredHeight = 39;
            nodo.GetComponent<Image>().color = new Color32(43, 75, 112, 255);
            nodo.GetComponent<Button>().onClick.AddListener(() => pulsar());
            var texto = Texto(nodo.transform, titulo, 19);
            texto.alignment = TextAlignmentOptions.Center;
            texto.rectTransform.anchorMin = Vector2.zero;
            texto.rectTransform.anchorMax = Vector2.one;
            texto.rectTransform.offsetMin = texto.rectTransform.offsetMax = Vector2.zero;
            return nodo;
        }

        [Serializable] public sealed class Unidad
        {
            public string id;
            public int vida, ataque, defensa, velocidad;
        }

        [Serializable] public sealed class Accion
        {
            public int turno, indiceAtacante, indiceObjetivo, dano, vidaRestante;
            public string atacante, objetivo;
            public bool atacantePropio;
        }

        [Serializable] public sealed class Resultado
        {
            public bool exito, victoria, repeticion;
            public string mensaje, idRival, fechaUtc;
            public int semilla, premio, saldo;
            public List<Unidad> equipoPropio, equipoRival;
            public List<Accion> battleLog;
        }
    }
}
