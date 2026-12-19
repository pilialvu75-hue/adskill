package dev.aivexus.adskill;

import java.util.HashMap;
import java.util.Map;

/** In-memory UX policy only. Never changes Android VPN or routes a packet. */
final class TorPerAppWarningSession {
    enum Next { UNCHANGED, BLOCK_UNKNOWN, AVVISO, RIPROVA, RIVEDI_PREFERENZA, CONTINUA_SENZA_VPN }
    enum Choice { DISMISS, RETRY, REVIEW_PREFERENCE, CONTINUE_WITHOUT_VPN }

    private final Map<String, Episode> episodes = new HashMap<>();
    private static final class Episode {
        final TorPerAppProfiles.Profile profile;
        final int uid;
        final Object token = new Object();
        boolean continueWithoutVpn;

        Episode(TorPerAppProfiles.Profile profile, int uid) {
            this.profile = profile;
            this.uid = uid;
        }
    }

    record Result(Next next, Object warningToken) {}
    record RouteWarning(TorPerAppProfiles.Assessment assessment, Result session) {}

    /** Classifies fresh synthetic observations before warning; no selection or connection changes. */
    RouteWarning evaluateRoute(String name, int uid, TorPerAppProfiles.Attribution attribution,
                               boolean installedInCurrentProfile, String self,
                               Map<String, TorPerAppProfiles.Profile> selected,
                               TorPerAppProfiles.Readiness readiness) {
        boolean validUid = uid >= 0;
        var effective = validUid ? attribution : TorPerAppProfiles.Attribution.INVALID_UID_OR_UNKNOWN;
        var assessment = TorPerAppProfiles.assess(selected, name, effective,
            installedInCurrentProfile, self, readiness);
        var profile = selected == null || name == null ? null : selected.get(name);
        return new RouteWarning(assessment, evaluate(name, uid, effective, installedInCurrentProfile,
            self, profile, assessment.decision()));
    }

    Result evaluate(String name, int uid, TorPerAppProfiles.Attribution attribution,
                    boolean installedInCurrentProfile, String self,
                    TorPerAppProfiles.Profile configuredProfile, TorPerAppProfiles.Decision current) {
        if (uid < 0 || attribution != TorPerAppProfiles.Attribution.EXACT_UID
            || !installedInCurrentProfile || !TorPerAppSelection.eligible(name, self)) {
            // The caller supplies a candidate package, not a verified owner. Never issue consent.
            if (name != null) episodes.remove(name);
            return new Result(Next.BLOCK_UNKNOWN, null);
        }
        if (configuredProfile == null || configuredProfile.mode() == TorPerAppProfiles.Mode.DIRECT
            || current.action() != TorPerAppProfiles.Action.BLOCK) {
            episodes.remove(name);
            return new Result(Next.UNCHANGED, null);
        }
        var episode = episodes.get(name);
        if (episode == null || uid != episode.uid || !configuredProfile.equals(episode.profile)) {
            episode = new Episode(configuredProfile, uid);
            episodes.put(name, episode);
        }
        return episode.continueWithoutVpn ? new Result(Next.CONTINUA_SENZA_VPN, null)
            : new Result(Next.AVVISO, episode.token);
    }

    /** Should be called only after a fresh evaluation through the trusted app-scoped UI. */
    Next choose(String name, int uid, Object warningToken, Choice choice) {
        var episode = episodes.get(name);
        if (episode == null || episode.uid != uid || episode.token != warningToken || episode.continueWithoutVpn)
            return Next.BLOCK_UNKNOWN;
        episodes.remove(name);
        if (choice == Choice.RETRY) return Next.RIPROVA;
        if (choice == Choice.REVIEW_PREFERENCE) return Next.RIVEDI_PREFERENZA;
        if (choice == Choice.DISMISS || choice == null) return Next.AVVISO;
        // Replace the ticket so a stale second UI action cannot replay the decision.
        var accepted = new Episode(episode.profile, uid);
        accepted.continueWithoutVpn = true;
        episodes.put(name, accepted);
        return Next.CONTINUA_SENZA_VPN;
    }

    void endEpisode(String name) { episodes.remove(name); }
    void endSession() { episodes.clear(); }
}
