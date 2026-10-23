"""Minimal stand-in for the OpenAI Responses API, to test CppPilot Cloud without spending.

Usage: python -I fake_openai.py [port]   (default 5090; matches appsettings.Development.json)
It answers every POST /v1/responses with a short streamed message and a fixed usage, and
prints the model and headers it received so the relay's rewriting can be checked.
"""
import json
import sys
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

USAGE = {"input_tokens": 1200, "input_tokens_details": {"cached_tokens": 200},
         "output_tokens": 300, "output_tokens_details": {"reasoning_tokens": 0},
         "total_tokens": 1500}


class Handler(BaseHTTPRequestHandler):
    def do_POST(self):
        body = json.loads(self.rfile.read(int(self.headers.get("Content-Length", 0))) or b"{}")
        print("POST", self.path, "model=", body.get("model"), "reasoning=", body.get("reasoning"),
              "service_tier=", body.get("service_tier"), "auth=", self.headers.get("Authorization"),
              flush=True)
        text = "Hello from the fake upstream."
        events = [
            {"type": "response.created", "response": {"id": "resp_fake"}},
            {"type": "response.output_item.added", "output_index": 0,
             "item": {"type": "message", "role": "assistant", "id": "msg_fake", "content": []}},
            {"type": "response.output_text.delta", "item_id": "msg_fake", "output_index": 0,
             "content_index": 0, "delta": text},
            {"type": "response.output_item.done", "output_index": 0,
             "item": {"type": "message", "role": "assistant", "id": "msg_fake",
                      "content": [{"type": "output_text", "text": text, "annotations": []}]}},
            {"type": "response.completed", "response": {"id": "resp_fake", "usage": USAGE}},
        ]
        if not body.get("stream"):
            self.send_response(200)
            self.send_header("Content-Type", "application/json")
            self.end_headers()
            self.wfile.write(json.dumps({"id": "resp_fake", "output": [], "usage": USAGE}).encode())
            return
        self.send_response(200)
        self.send_header("Content-Type", "text/event-stream")
        self.end_headers()
        for event in events:
            self.wfile.write(("event: %s\ndata: %s\n\n" % (event["type"], json.dumps(event))).encode())
            self.wfile.flush()

    def do_GET(self):
        print("GET", self.path, flush=True)
        self.send_response(404)
        self.end_headers()


ThreadingHTTPServer(("127.0.0.1", int(sys.argv[1]) if len(sys.argv) > 1 else 5090), Handler).serve_forever()
