using System;
using Unity.Services.Analytics;
using Unity.Services.Core;
using UnityEngine;
using UnityEngine.UnityConsent;

namespace Cloud2026.Services
{
    public static class Telemetria
    {
        private static bool inicio;
        public static bool Permitida => EndUserConsent.GetConsentState().AnalyticsIntent == ConsentStatus.Granted;

        public static void CambiarConsentimiento(bool permitir)
        {
            var estado = EndUserConsent.GetConsentState();
            estado.AnalyticsIntent = permitir ? ConsentStatus.Granted : ConsentStatus.Denied;
            EndUserConsent.SetConsentState(estado);
            SesionIniciada();
        }

        public static void SesionIniciada()
        {
            if (inicio || !Permitida || UnityServices.State != ServicesInitializationState.Initialized) return;
            inicio = true;
            Registrar("juego_iniciado");
        }

        public static void Registrar(string nombre, params (string clave, object valor)[] valores)
        {
            if (!Permitida || UnityServices.State != ServicesInitializationState.Initialized) return;
            try
            {
                var evento = new CustomEvent(nombre);
                foreach (var (clave, valor) in valores)
                    evento.Add(clave, valor);
                AnalyticsService.Instance.RecordEvent(evento);
            }
            catch (Exception)
            {
                Debug.LogWarning($"No se pudo registrar el evento {nombre}.");
            }
        }
    }
}
