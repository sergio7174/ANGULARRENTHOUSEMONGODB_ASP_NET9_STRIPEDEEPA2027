# agent-py/app/main.py
import asyncio
from contextlib import asynccontextmanager
import hmac
import os
from pathlib import Path
import re
from typing import Any, Literal
from urllib.parse import quote

import httpx
from dotenv import load_dotenv
from fastapi import Depends, FastAPI, Header, HTTPException, status
from pydantic import BaseModel, Field

from app.nest_client import NestBookingError, confirm_booking_in_nest

load_dotenv(Path(__file__).resolve().parent.parent / ".env")


def get_expected_internal_key() -> str:
    return (
        os.getenv("AGENT_INTERNAL_API_KEY")
        or os.getenv("AGENT_INTERNAL_KEY")
        or ""
    ).strip()


async def verify_internal_key(
    x_agent_internal_key: str | None = Header(
        default=None, alias="X-Agent-Internal-Key"
    ),
) -> None:
    expected = get_expected_internal_key()
    if not expected:
        raise HTTPException(
            status_code=status.HTTP_503_SERVICE_UNAVAILABLE,
            detail="AGENT_INTERNAL_KEY is not configured on agent-py",
        )
    if not x_agent_internal_key or not hmac.compare_digest(
        x_agent_internal_key, expected
    ):
        raise HTTPException(
            status_code=status.HTTP_401_UNAUTHORIZED,
            detail="Invalid or missing X-Agent-Internal-Key",
        )


class InvokeRequest(BaseModel):
    runId: str = Field(..., min_length=1)
    threadId: str = Field(..., min_length=1)
    userId: str = Field(..., min_length=1)
    prompt: str = Field(..., min_length=1)
    context: dict[str, Any] = Field(default_factory=dict)


class ResumeRequest(BaseModel):
    runId: str = Field(..., min_length=1)
    threadId: str = Field(..., min_length=1)
    userId: str = Field(..., min_length=1)
    approvalId: str = Field(..., min_length=1)
    approved: bool
    payload: dict[str, Any] = Field(default_factory=dict)
    note: str | None = None


class AgentStep(BaseModel):
    stepIndex: int
    nodeOrAgent: str
    toolName: str | None = None
    summary: str


class ProposedAction(BaseModel):
    toolName: str
    actionSummary: str
    payload: dict[str, Any]


class AgentExecutionResponse(BaseModel):
    runId: str
    threadId: str
    status: Literal["awaiting_approval", "completed", "failed"]
    steps: list[AgentStep] = Field(default_factory=list)
    proposedAction: ProposedAction | None = None
    output: dict[str, Any] | str | None = None
    error: str | None = None


class HouseLookupError(RuntimeError):
    """Raised when NestJS cannot return a matching house."""


def extract_role(context: dict[str, Any]) -> Literal["tenant", "owner"]:
    raw_role = str(context.get("role") or "tenant").strip().lower()
    return "owner" if raw_role == "owner" else "tenant"


def extract_house_code(context: dict[str, Any], prompt: str) -> str:
    for key in ("houseCode", "house_code"):
        val = str(context.get(key) or "").strip()
        if val:
            return val

    match = re.search(
        r"\b(?:house\s*(?:with\s*)?code|code)\s*[:#-]?\s*([A-Za-z0-9_-]+)",
        prompt,
        re.IGNORECASE,
    )
    return match.group(1).strip() if match else ""


def get_nest_base_url() -> str:
    return (
        os.getenv("NEST_API_URL")
        or os.getenv("BACKEND_URL")
        or "http://localhost:5000"
    ).rstrip("/")


async def find_available_house_by_code(house_code: str) -> dict[str, Any]:
    base_url = get_nest_base_url()
    #url = f"{base_url}/api/house/available-by-code/{quote(house_code, safe='')}"
    url = f"{base_url}/api/house/available-by-code/{quote(house_code, safe='')}"
    print("Im at main.py - find_available_house_by_code - line 125 - house_code: " , {house_code})

    try:
        async with httpx.AsyncClient(timeout=15.0) as client:
            response = await client.get(url)
    except httpx.HTTPError as exc:
        raise HouseLookupError(
            f"Could not reach NestJS house lookup at {base_url}."
        ) from exc

    if response.status_code == status.HTTP_404_NOT_FOUND:
        raise HouseLookupError(
            f"No available house was found with house code '{house_code}'."
        )
    if response.is_error:
        raise HouseLookupError(
            f"NestJS house lookup failed with HTTP {response.status_code}."
        )

    try:
        data = response.json()
    except ValueError as exc:
        raise HouseLookupError(
            "NestJS returned invalid JSON for the house."
        ) from exc

    house = data.get("house") if isinstance(data, dict) else None
    if not isinstance(house, dict):
        raise HouseLookupError("NestJS returned no house record.")
    return house


async def find_house_by_code_for_owner(
    house_code: str, owner_id: str
) -> dict[str, Any]:
    base_url = get_nest_base_url()
    encoded_code = quote(house_code, safe="")
    headers = {"X-Agent-Internal-Key": get_expected_internal_key()}
    candidate_urls = [
        f"{base_url}/api/house/by-code/{encoded_code}",
        f"{base_url}/api/house/available-by-code/{encoded_code}",
    ]

    last_error = f"No house was found with house code '{house_code}'."

    try:
        async with httpx.AsyncClient(timeout=15.0) as client:
            for url in candidate_urls:
                response = await client.get(url, headers=headers)
                if response.status_code == status.HTTP_404_NOT_FOUND:
                    continue
                if response.is_error:
                    last_error = (
                        f"NestJS house lookup failed with HTTP {response.status_code}."
                    )
                    continue
                try:
                    data = response.json()
                except ValueError as exc:
                    raise HouseLookupError(
                        "NestJS returned invalid JSON for the house."
                    ) from exc

                house = data.get("house") if isinstance(data, dict) else None
                if isinstance(house, dict):
                    house_owner_id = str(
                        house.get("ownerId") or house.get("userId") or ""
                    ).strip()
                    if house_owner_id and house_owner_id != owner_id.strip():
                        raise HouseLookupError(
                            f"House '{house_code}' does not belong to owner '{owner_id}'."
                        )
                    return house
    except httpx.HTTPError as exc:
        raise HouseLookupError(
            f"Could not reach NestJS house lookup at {base_url}."
        ) from exc

    raise HouseLookupError(last_error)


@asynccontextmanager
async def lifespan(app: FastAPI):
    app.state.ready = True
    try:
        yield
    finally:
        app.state.ready = False


app = FastAPI(
    title="HouseRenting Agent Service",
    version="0.1.0",
    lifespan=lifespan,
)


@app.get("/health")
async def health() -> dict[str, Any]:
    return {
        "status": "ok",
        "service": "agent-py",
        "ready": bool(getattr(app.state, "ready", False)),
    }


@app.post(
    "/api/agent/invoke",
    response_model=AgentExecutionResponse,
    dependencies=[Depends(verify_internal_key)],
)
@app.post(
    "/agent/invoke",
    response_model=AgentExecutionResponse,
    dependencies=[Depends(verify_internal_key)],
)
async def invoke_agent(req: InvokeRequest) -> AgentExecutionResponse:
    role = extract_role(req.context)
    house_code = extract_house_code(req.context, req.prompt)
    if not house_code:
        return AgentExecutionResponse(
            runId=req.runId,
            threadId=req.threadId,
            status="failed",
            steps=[],
            error="Provide a houseCode to look up a house.",
        )

    if role == "owner":
        try:
            house = await find_house_by_code_for_owner(house_code, req.userId)
        except HouseLookupError as exc:
            return AgentExecutionResponse(
                runId=req.runId,
                threadId=req.threadId,
                status="failed",
                steps=[
                    AgentStep(
                        stepIndex=0,
                        nodeOrAgent="owner_house_lookup",
                        toolName="find_house_by_code_for_owner",
                        summary=f"Owner house lookup failed for code {house_code}.",
                    )
                ],
                error=str(exc),
            )

        resolved_code = str(house.get("houseCode") or house_code)
        resolved_id = str(house.get("_id") or "").strip()
        return AgentExecutionResponse(
            runId=req.runId,
            threadId=req.threadId,
            status="completed",
            steps=[
                AgentStep(
                    stepIndex=0,
                    nodeOrAgent="owner_house_lookup",
                    toolName="find_house_by_code_for_owner",
                    summary=f"Resolved house {resolved_code} for owner {req.userId}.",
                ),
                AgentStep(
                    stepIndex=1,
                    nodeOrAgent="owner_status_summary",
                    summary=f"Prepared house summary for {resolved_code}.",
                ),
            ],
            proposedAction=None,
            output={
                "role": "owner",
                "houseCode": resolved_code,
                "houseId": resolved_id,
                "city": house.get("city"),
                "state": house.get("state"),
                "street": house.get("street"),
                "RentPrice": house.get("RentPrice"),
                "checkIn": req.context.get("checkIn"),
                "checkOut": req.context.get("checkOut"),
            },
            error=None,
        )

    try:
        house = await find_available_house_by_code(house_code)
    except HouseLookupError as exc:
        return AgentExecutionResponse(
            runId=req.runId,
            threadId=req.threadId,
            status="failed",
            steps=[
                AgentStep(
                    stepIndex=0,
                    nodeOrAgent="house_lookup",
                    toolName="find_available_house_by_code",
                    summary=f"House lookup failed for code {house_code}.",
                )
            ],
            error=str(exc),
        )

    house_id = str(house.get("_id") or "").strip()
    owner_id = str(house.get("ownerId") or "").strip()
    if not house_id or not owner_id:
        return AgentExecutionResponse(
            runId=req.runId,
            threadId=req.threadId,
            status="failed",
            steps=[
                AgentStep(
                    stepIndex=0,
                    nodeOrAgent="house_lookup",
                    toolName="find_available_house_by_code",
                    summary=f"Found house {house_code}, but its owner or ID is missing.",
                )
            ],
            error="The available house record is missing its ownerId or database ID.",
        )

    booking_payload = {
        "ownerId": owner_id,
        "ownerfullname": house.get("ownerfullname"),
        "owneremail": house.get("owneremail"),
        "tenantId": req.userId,
        "tenantfullname": req.context.get("tenantfullname"),
        "tenantemail": req.context.get("tenantemail"),
        "houseId": house_id,
        "houseCode": str(house.get("houseCode") or house_code),
        "state": house.get("state"),
        "city": house.get("city"),
        "street": house.get("street"),
        "image": house.get("image"),
        "RentPrice": house.get("RentPrice"),
        "checkIn": req.context.get("checkIn"),
        "checkOut": req.context.get("checkOut"),
    }
    city = str(house.get("city") or "").strip()
    state_name = str(house.get("state") or "").strip()
    location = ", ".join(part for part in (city, state_name) if part)
    action_summary = f"Create a booking for {house_code}"
    if location:
        action_summary += f" in {location}"

    return AgentExecutionResponse(
        runId=req.runId,
        threadId=req.threadId,
        status="awaiting_approval",
        steps=[
            AgentStep(
                stepIndex=0,
                nodeOrAgent="house_lookup",
                toolName="find_available_house_by_code",
                summary=f"Found available house {house_code}.",
            ),
            AgentStep(
                stepIndex=1,
                nodeOrAgent="booking_planner",
                toolName="confirm_booking_in_nest",
                summary=f"Prepared the booking proposal for house {house_code}.",
            ),
        ],
        proposedAction=ProposedAction(
            toolName="confirm_booking_in_nest",
            actionSummary=action_summary,
            payload=booking_payload,
        ),
        output=None,
        error=None,
    )


@app.post(
    "/api/agent/resume",
    response_model=AgentExecutionResponse,
    dependencies=[Depends(verify_internal_key)],
)
@app.post(
    "/agent/resume",
    response_model=AgentExecutionResponse,
    dependencies=[Depends(verify_internal_key)],
)
async def resume_agent(req: ResumeRequest) -> AgentExecutionResponse:
    if not req.approved:
        return AgentExecutionResponse(
            runId=req.runId,
            threadId=req.threadId,
            status="completed",
            steps=[
                AgentStep(
                    stepIndex=1,
                    nodeOrAgent="hitl_gate",
                    toolName="confirm_booking_in_nest",
                    summary=req.note or "Action rejected by user",
                )
            ],
            proposedAction=None,
            output={"approved": False},
            error=None,
        )

    try:
        booking = await asyncio.to_thread(
            confirm_booking_in_nest,
            run_id=req.runId,
            user_id=req.userId,
            payload=req.payload,
            approval_note=req.note,
        )
    except NestBookingError as exc:
        return AgentExecutionResponse(
            runId=req.runId,
            threadId=req.threadId,
            status="failed",
            steps=[
                AgentStep(
                    stepIndex=1,
                    nodeOrAgent="hitl_gate",
                    toolName="confirm_booking_in_nest",
                    summary="The approved booking could not be created.",
                )
            ],
            error=str(exc),
        )

    return AgentExecutionResponse(
        runId=req.runId,
        threadId=req.threadId,
        status="completed",
        steps=[
            AgentStep(
                stepIndex=1,
                nodeOrAgent="hitl_gate",
                toolName="confirm_booking_in_nest",
                summary="Approved and created the booking in NestJS.",
            )
        ],
        proposedAction=None,
        output={"approved": True, "booking": booking},
        error=None,
    )

# Activate the virtual environment
# .venv\Scripts\Activate.ps1

# set -a && [ -f .env ] && source .env && set +a
# uvicorn app.main:app --host 0.0.0.0 --port 8000 --reload