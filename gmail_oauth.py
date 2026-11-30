import argparse
import json
from pathlib import Path


SCOPES = ["https://www.googleapis.com/auth/gmail.readonly"]
PORT = 8080
CALLBACK_URL = f"http://localhost:{PORT}"


def main():
    parser = argparse.ArgumentParser(description="Get a Gmail OAuth refresh token.")
    parser.add_argument("credentials", type=Path, nargs="?", default=Path("credentials.json"))
    args = parser.parse_args()

    try:
        client_config = json.loads(args.credentials.read_text(encoding="utf-8-sig"))
    except (OSError, ValueError) as error:
        parser.error(str(error))

    trailing_slash = True
    if "installed" not in client_config:
        if "web" not in client_config:
            parser.error("Use a Google OAuth client credentials JSON file.")
        redirects = client_config["web"].get("redirect_uris", [])
        trailing_slash = f"{CALLBACK_URL}/" in redirects
        if not trailing_slash and CALLBACK_URL not in redirects:
            parser.error(
                f"Use Desktop app credentials or register {CALLBACK_URL} on the Web client "
                "and download the updated JSON."
            )

    from google_auth_oauthlib.flow import InstalledAppFlow

    flow = InstalledAppFlow.from_client_secrets_file(str(args.credentials), SCOPES)
    credentials = flow.run_local_server(
        port=PORT,
        redirect_uri_trailing_slash=trailing_slash,
        authorization_prompt_message=None,
        timeout_seconds=180,
        access_type="offline",
        prompt="consent",
    )
    if not credentials.refresh_token:
        parser.exit(1, "Google did not return a refresh token.\n")

    print("CLIENT_ID:", credentials.client_id)
    print("CLIENT_SECRET:", credentials.client_secret)
    print("REFRESH_TOKEN:", credentials.refresh_token)


if __name__ == "__main__":
    main()
