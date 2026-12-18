package dev.aivexus.geckoprobe;

import org.mozilla.geckoview.WebRequestError;

final class EverydayLoadError {
    record Explanation(String title, String suggestion, String reference) {
        String html() {
            return "data:text/html;charset=utf-8;base64," + android.util.Base64.encodeToString(
                ("<!doctype html><meta charset=utf-8><meta name=viewport content='width=device-width,initial-scale=1'>"
                 +"<title>"+title+"</title><h1>"+title+"</h1><p>"+suggestion+"</p><p>Riferimento: "+reference+"</p>")
                 .getBytes(java.nio.charset.StandardCharsets.UTF_8), android.util.Base64.NO_WRAP);
        }
    }
    static Explanation explain(WebRequestError error) {
        if (error == null) return null;
        return switch (error.code) {
            case WebRequestError.ERROR_UNKNOWN_HOST ->
                new Explanation("Sito non trovato", "Controlla il nome del sito o la connessione DNS.", "DNS");
            case WebRequestError.ERROR_OFFLINE ->
                new Explanation("Connessione assente", "Controlla il Wi-Fi o i dati mobili, poi riprova.", "OFFLINE");
            case WebRequestError.ERROR_SECURITY_BAD_CERT, WebRequestError.ERROR_BAD_HSTS_CERT ->
                new Explanation("Certificato non valido", "La connessione è stata interrotta per sicurezza. Controlla l’indirizzo e la data del telefono.", "TLS-CERT");
            case WebRequestError.ERROR_SECURITY_SSL ->
                new Explanation("Connessione sicura non riuscita", "Il sito non ha stabilito una connessione HTTPS sicura.", "TLS");
            case WebRequestError.ERROR_MALFORMED_URI, WebRequestError.ERROR_UNKNOWN_PROTOCOL ->
                new Explanation("Indirizzo non valido", "Controlla l’indirizzo HTTPS.", "URL");
            case WebRequestError.ERROR_NET_TIMEOUT, WebRequestError.ERROR_CONNECTION_REFUSED,
                 WebRequestError.ERROR_NET_RESET, WebRequestError.ERROR_NET_INTERRUPT,
                 WebRequestError.ERROR_PROXY_CONNECTION_REFUSED, WebRequestError.ERROR_UNKNOWN_PROXY_HOST ->
                new Explanation("Connessione al sito non riuscita", "Riprova fra poco o verifica la connessione.", "RETE");
            default -> null;
        };
    }
}
