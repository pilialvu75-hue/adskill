"""Offline check for sanitized counters from a future disposable two-UID Android lab."""
import json
import sys
import unittest

# Probe names encode the synthetic UID role and test sequence, not real identifiers.
# (tunnel-deliveries, underlying-selected-deliveries, underlying-control-deliveries)
EXPECTED = {
    **{n: (1, 0, 1) for n in ("tcp4", "tcp6", "dns_a", "dns_aaaa")},
    **{n: (0, 0, 1) for n in ("unsupported_udp4", "unsupported_udp6", "quic", "bootstrap_pending",
                              "transport_disconnect", "dns_to_tor", "tor_to_dns", "vpn_revoked")},
}
FIELDS = ("proxied_selected", "underlying_selected", "underlying_control")


def check(counts):
    if not isinstance(counts, dict) or set(counts) != set(EXPECTED):
        raise ValueError("Missing or extra probe; results are not comparable")
    for scenario, expectation in EXPECTED.items():
        values = counts[scenario]
        if (not isinstance(values, dict) or set(values) != set(FIELDS)
                or any(type(v) is not int or v < 0 for v in values.values())):
            raise ValueError(f"{scenario}: invalid counter format")
        if tuple(values[k] for k in FIELDS) != expectation:
            raise ValueError(f"{scenario}: unexpected tunnel or direct-network counters")


class CounterFixture(unittest.TestCase):
    @staticmethod
    def synthetic():
        return {key: dict(zip(FIELDS, expected)) for key, expected in EXPECTED.items()}

    def test_positive(self):
        check(self.synthetic())

    def test_selected_leak_and_silent_control_are_both_failures(self):
        for probe, channel, amount in (("tcp6", "underlying_selected", 1),
                                       ("dns_aaaa", "underlying_selected", 1),
                                       ("vpn_revoked", "underlying_selected", 1),
                                       ("unsupported_udp6", "proxied_selected", 1),
                                       ("dns_to_tor", "underlying_control", 0)):
            with self.subTest(probe=probe, channel=channel), self.assertRaises(ValueError):
                counts = self.synthetic()
                counts[probe][channel] = amount
                check(counts)

    def test_probe_omission_fails(self):
        counts = self.synthetic()
        counts.pop("tor_to_dns")
        with self.assertRaises(ValueError):
            check(counts)


if __name__ == "__main__":
    if len(sys.argv) == 2:
        with open(sys.argv[1], encoding="utf-8") as evidence:
            check(json.load(evidence))
        print("PASS: supplied lab counters satisfy the strict release gate; provenance is not authenticated")
    else:
        unittest.main(verbosity=2)
