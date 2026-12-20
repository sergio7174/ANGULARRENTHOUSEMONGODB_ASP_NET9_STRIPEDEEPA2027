# agent-py/app/nest_client.py
from __future__ import annotations

import os
from typing import Any
import httpx


class NestBookingError(RuntimeError):
    """Raised when the NestJS backend rejects or fails a booking request."""


def _first_non_empty_str(*values: Any) -> str | None:
    for value in values:
        if value is not None:
            text = str(value).strip()
            if text != "":
                return text
    return None


def _build_booking_dto_payload(
    *,
    user_id: str,
    payload: dict[str, Any],
    approval_note: str | None = None,
) -> dict[str, Any]:
    """Build the booking fields accepted by the active NestJS booking route."""
    check_in = _first_non_empty_str(
        payload.get("checkIn"), payload.get("check_in")
    )
    check_out = _first_non_empty_str(
        payload.get("checkOut"), payload.get("check_out")
    )

    dto_body: dict[str, Any] = {
        "ownerId": _first_non_empty_str(payload.get("ownerId")),
        "ownerfullname": _first_non_empty_str(payload.get("ownerfullname")),
        "owneremail": _first_non_empty_str(payload.get("owneremail")),
        "tenantId": user_id,
        "tenantfullname": _first_non_empty_str(payload.get("tenantfullname")),
        "tenantemail": _first_non_empty_str(payload.get("tenantemail")),
        "houseId": _first_non_empty_str(
            payload.get("houseId"), payload.get("propertyId")
        ),
        "houseCode": _first_non_empty_str(
            payload.get("houseCode"), payload.get("house_code")
        ),
        "checkIn": check_in,
        "checkOut": check_out,
        "state": _first_non_empty_str(payload.get("state")),
        "city": _first_non_empty_str(payload.get("city")),
        "street": _first_non_empty_str(payload.get("street")),
        "image": _first_non_empty_str(payload.get("image")),
        "RentPrice": payload.get("RentPrice"),
    }

    missing = [
        key
        for key in ("ownerId", "houseId", "houseCode")
        if not dto_body[key]
    ]
    if missing:
        raise NestBookingError(
            f"Approved booking is missing required house data: {', '.join(missing)}."
        )

    cleaned_note = _first_non_empty_str(
        approval_note, payload.get("approvalNote")
    )
    if cleaned_note:
        dto_body["approvalNote"] = cleaned_note[:500]
    return {key: value for key, value in dto_body.items() if value is not None}


def confirm_booking_in_nest(
    *,
    run_id: str,
    user_id: str,
    payload: dict[str, Any],
    approval_note: str | None = None,
) -> dict[str, Any]:
    base_url = (
        os.getenv("NEST_API_URL")
        or os.getenv("BACKEND_URL")
        or "http://localhost:5000"
    ).rstrip("/")
    bookings_path = (
        os.getenv("NEST_BOOKINGS_PATH") or "/api/booking/agent-create"
    )
    url = (
        f"{base_url}"
        f"{bookings_path if bookings_path.startswith('/') else '/' + bookings_path}"
    )

    headers: dict[str, str] = {
        "Content-Type": "application/json",
        "X-Run-Id": run_id,
        "X-User-Id": user_id,
    }
    internal_key = (
        os.getenv("AGENT_INTERNAL_API_KEY")
        or os.getenv("AGENT_INTERNAL_KEY")
        or ""
    ).strip()
    if not internal_key:
        raise NestBookingError(
            "AGENT_INTERNAL_API_KEY is not configured in agent-py."
        )
    headers["X-Agent-Internal-Key"] = internal_key

    request_body = _build_booking_dto_payload(
        user_id=user_id,
        payload=payload,
        approval_note=approval_note,
    )

    try:
        with httpx.Client(timeout=15.0) as client:
            response = client.post(url, json=request_body, headers=headers)
            response.raise_for_status()
            data = response.json()
    except httpx.HTTPStatusError as exc:
        raise NestBookingError(
            f"NestJS booking endpoint returned {exc.response.status_code}: {exc.response.text}"
        ) from exc
    except httpx.HTTPError as exc:
        raise NestBookingError(
            f"Failed to reach NestJS backend at {url}: {exc}"
        ) from exc

    if isinstance(data, dict):
        return data
    return {"booked": True, "data": data}