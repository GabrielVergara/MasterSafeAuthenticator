#!/usr/bin/env python3
# File:    announce.py
# Project: MasterSafe
# Author:  Gabriel Vergara Ezcurdia
# License: See LICENSE
#
# Announces a published release on Mastodon and Bluesky. Used by .github/workflows/announce.yml.
#   announce.py <version> [--dry-run] [--only all|bluesky|mastodon]
# A service is skipped when its secrets are missing. Secrets (environment): MASTODON_URL (for example https://mastodon.social),
# MASTODON_TOKEN (scope write:statuses), BLUESKY_HANDLE, BLUESKY_APP_PASSWORD (an app password, never the account password).
import http.client
import json
import os
import ssl
import sys
import urllib.parse

REPO = "GabrielVergara/MasterSafeAuthenticator"


def message(version):
    url = f"https://github.com/{REPO}/releases/tag/v{version}"
    text = (f"MasterSafe Authenticator {version} is out: a private, offline authenticator and password vault with "
            f"post-quantum encryption, for Windows and Linux. Source-available, every release signed.\n\n{url}\n\n"
            "#2FA #privacy #passwordmanager")
    return text, url


def post(url, payload, headers):
    """Posts JSON over https only, with the certificate checked (no other scheme can be reached), and fails on any status other than 2xx."""
    parts = urllib.parse.urlsplit(url)
    if parts.scheme != "https" or not parts.hostname:
        raise SystemExit(f"Refusing to post to a non-https address: {parts.scheme}://{parts.hostname}")
    # Python 3 with the default SSL context checks the certificate and the host name.
    # nosemgrep: python.lang.security.audit.httpsconnection-detected.httpsconnection-detected
    connection = http.client.HTTPSConnection(parts.hostname, parts.port, timeout=30, context=ssl.create_default_context())
    try:
        connection.request("POST", parts.path + (f"?{parts.query}" if parts.query else ""), json.dumps(payload).encode(),
                           {"Content-Type": "application/json", **headers})
        response = connection.getresponse()
        body = response.read()
        if not 200 <= response.status < 300:
            raise SystemExit(f"{parts.hostname}{parts.path}: HTTP {response.status} {response.reason}")
        return json.loads(body)
    finally:
        connection.close()


def mastodon(text, dry):
    base, token = os.environ.get("MASTODON_URL", "").rstrip("/"), os.environ.get("MASTODON_TOKEN", "")
    if not base or not token:
        print("Mastodon: MASTODON_URL or MASTODON_TOKEN is not set, skipped.")
        return
    if not base.startswith("https://"):
        raise SystemExit("Mastodon: MASTODON_URL must start with https://.")
    if dry:
        print(f"Mastodon (dry run) -> {base}/api/v1/statuses\n{text}\n")
        return
    result = post(f"{base}/api/v1/statuses", {"status": text, "visibility": "public", "language": "en"},
                  {"Authorization": f"Bearer {token}"})
    print("Mastodon: posted", result.get("url"))


def facets(text):
    """Makes the link and the hashtags clickable on Bluesky. Positions are UTF-8 byte offsets."""
    raw, found = text.encode(), []
    for word in text.replace("\n", " ").split(" "):
        kind = "link" if word.startswith("https://") else "tag" if word.startswith("#") else None
        if not kind:
            continue
        start = raw.index(word.encode())
        feature = ({"$type": "app.bsky.richtext.facet#link", "uri": word} if kind == "link"
                   else {"$type": "app.bsky.richtext.facet#tag", "tag": word[1:]})
        found.append({"index": {"byteStart": start, "byteEnd": start + len(word.encode())}, "features": [feature]})
    return found


def bluesky(text, dry):
    handle, password = os.environ.get("BLUESKY_HANDLE", ""), os.environ.get("BLUESKY_APP_PASSWORD", "")
    if not handle or not password:
        print("Bluesky: BLUESKY_HANDLE or BLUESKY_APP_PASSWORD is not set, skipped.")
        return
    record = {"$type": "app.bsky.feed.post", "text": text, "facets": facets(text), "langs": ["en"],
              "createdAt": __import__("datetime").datetime.now(__import__("datetime").timezone.utc).strftime("%Y-%m-%dT%H:%M:%S.000Z")}
    if dry:
        print(f"Bluesky (dry run) as {handle}\n{json.dumps(record, indent=1)}\n")
        return
    session = post("https://bsky.social/xrpc/com.atproto.server.createSession", {"identifier": handle, "password": password}, {})
    result = post("https://bsky.social/xrpc/com.atproto.repo.createRecord",
                  {"repo": session["did"], "collection": "app.bsky.feed.post", "record": record},
                  {"Authorization": f"Bearer {session['accessJwt']}"})
    print("Bluesky: posted", result.get("uri"))


def main():
    argv = sys.argv[1:]
    only = "all"
    if "--only" in argv:
        index = argv.index("--only")
        only = argv[index + 1] if index + 1 < len(argv) else ""
        del argv[index:index + 2]
    args = [a for a in argv if not a.startswith("--")]
    if len(args) != 1 or only not in ("all", "bluesky", "mastodon"):
        sys.exit("usage: announce.py <version> [--dry-run] [--only all|bluesky|mastodon]")
    version, dry = args[0].lstrip("v"), "--dry-run" in argv
    text, _ = message(version)
    if only in ("all", "mastodon"):
        mastodon(text, dry)
    if only in ("all", "bluesky"):
        bluesky(text, dry)


if __name__ == "__main__":
    main()
