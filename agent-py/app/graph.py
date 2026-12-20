from __future__ import annotations

import os
from typing import Any, TypedDict
from langgraph.checkpoint.postgres import PostgresSaver
from langgraph.graph import END, START, StateGraph
from langgraph.types import Command, interrupt
from psycopg import Connection
from psycopg.rows import DictRow, dict_row
from psycopg_pool import ConnectionPool
from app.nest_client import NestBookingError, confirm_booking_in_nest


class AgentState(TypedDict, total=False):
    run_id: str
    user_id: str
    prompt: str
    context: dict[str, Any]
    plan: list[str]
    proposed_action: dict[str, Any] | None
    approval_decision: dict[str, Any] | None
    steps: list[dict[str, Any]]
    result: dict[str, Any] | str | None


def _append_step(
    state: AgentState,
    node_or_agent: str,
    summary: str,
    tool_name: str | None = None,
) -> list[dict[str, Any]]:
    current = list(state.get("steps") or [])
    current.append(
        {
            "stepIndex": len(current),
            "nodeOrAgent": node_or_agent,
            "toolName": tool_name,
            "summary": summary,
        }
    )
    return current


def planner_and_research_node(state: AgentState) -> dict[str, Any]:
    """Deep-agent planning & context-gathering step before proposing a mutation."""
    prompt = state.get("prompt", "")
    ctx = state.get("context") or {}

    property_id = str(ctx.get("propertyId") or "prop_naguanagua_101")
    check_in = str(ctx.get("checkIn") or "2027-01-10")
    check_out = str(ctx.get("checkOut") or "2027-01-15")
    guests = int(ctx.get("guests") or 2)

    proposed = {
        "toolName": "confirm_property_booking",
        "actionSummary": (
            f"Create rental booking for property '{property_id}' from {check_in} "
            f"to {check_out} for {guests} guest(s)."
        ),
        "payload": {
            "propertyId": property_id,
            "checkIn": check_in,
            "checkOut": check_out,
            "guests": guests,
            "requestedByUserId": state.get("user_id"),
            "sourcePrompt": prompt,
        },
    }

    steps = _append_step(
        state,
        node_or_agent="PlannerAgent",
        tool_name="draft_booking_proposal",
        summary=f"Prepared booking proposal for {property_id} ({check_in} -> {check_out}).",
    )

    return {
        "plan": [
            "Inspect booking request & availability context",
            "Request human approval for confirm_property_booking",
            "Execute booking or record rejection",
        ],
        "proposed_action": proposed,
        "steps": steps,
    }


def hitl_approval_node(state: AgentState) -> dict[str, Any]:
    """Pauses execution for human approval before committing a HouseRenting booking."""
    proposed = state.get("proposed_action") or {}
    decision = interrupt(
        {
            "type": "hitl_approval_required",
            "proposedAction": proposed,
        }
    )

    approved = bool(isinstance(decision, dict) and decision.get("approved"))
    note = decision.get("note") if isinstance(decision, dict) else None

    steps = _append_step(
        state,
        node_or_agent="HitlGate",
        tool_name=proposed.get("toolName"),
        summary=(
            f"Human {'approved' if approved else 'rejected'} action"
            + (f" (note: {note})" if note else "")
            + "."
        ),
    )

    return {
        "approval_decision": {"approved": approved, "note": note},
        "steps": steps,
    }


def execute_or_cancel_node(state: AgentState) -> dict[str, Any]:
    """Commits the approved action via NestJS (or closes cleanly if rejected)."""
    decision = state.get("approval_decision") or {}
    proposed = state.get("proposed_action") or {}
    payload = proposed.get("payload") or {}
    run_id = str(state.get("run_id") or "")
    user_id = str(state.get("user_id") or "")
    note = decision.get("note") if isinstance(decision.get("note"), str) else None

    if not decision.get("approved"):
        steps = _append_step(
            state,
            node_or_agent="ExecutionAgent",
            tool_name=proposed.get("toolName"),
            summary="Skipped booking creation because approval was not granted.",
        )
        return {
            "steps": steps,
            "result": {
                "booked": False,
                "status": "cancelled_by_user",
                "note": note,
            },
        }

    try:
        nest_booking = confirm_booking_in_nest(
            run_id=run_id,
            user_id=user_id,
            payload=payload,
            approval_note=note,
        )
    except NestBookingError as exc:
        steps = _append_step(
            state,
            node_or_agent="ExecutionAgent",
            tool_name=proposed.get("toolName"),
            summary=f"NestJS booking call failed: {exc}",
        )
        return {
            "steps": steps,
            "result": {
                "booked": False,
                "status": "booking_api_error",
                "error": str(exc),
            },
        }

    booking_id = (
        nest_booking.get("id")
        or nest_booking.get("bookingId")
        or nest_booking.get("_id")
        or f"bk_{run_id[:8]}"
    )

    steps = _append_step(
        state,
        node_or_agent="ExecutionAgent",
        tool_name=proposed.get("toolName"),
        summary=f"Confirmed booking {booking_id} via NestJS for {payload.get('propertyId')}.",
    )

    return {
        "steps": steps,
        "result": {
            "booked": True,
            "bookingId": booking_id,
            "booking": nest_booking,
        },
    }


_builder = StateGraph(AgentState)
_builder.add_node("planner_and_research", planner_and_research_node)
_builder.add_node("hitl_approval", hitl_approval_node)
_builder.add_node("execute_or_cancel", execute_or_cancel_node)

_builder.add_edge(START, "planner_and_research")
_builder.add_edge("planner_and_research", "hitl_approval")
_builder.add_edge("hitl_approval", "execute_or_cancel")
_builder.add_edge("execute_or_cancel", END)


def _configure_conn(conn: Connection[DictRow]) -> None:
    conn.autocommit = True


class PersistentAgentRuntime:
    def __init__(self, db_uri: str) -> None:
        self._db_uri = db_uri
        self._pool: ConnectionPool[Connection[DictRow]] | None = None
        self._graph: Any = None

    def startup(self) -> None:
        pool: ConnectionPool[Connection[DictRow]] = ConnectionPool(
            conninfo=self._db_uri,
            min_size=1,
            max_size=10,
            open=True,
            connection_class=Connection[DictRow],
            kwargs={"row_factory": dict_row},
            configure=_configure_conn,
        )
        self._pool = pool
        checkpointer = PostgresSaver(pool)
        checkpointer.setup()
        self._graph = _builder.compile(checkpointer=checkpointer)

    def shutdown(self) -> None:
        if self._pool is not None:
            self._pool.close()
            self._pool = None
        self._graph = None

    @property
    def graph(self) -> Any:
        if self._graph is None:
            raise RuntimeError("Agent runtime has not been initialized.")
        return self._graph


def _get_db_uri() -> str:
    uri = os.getenv("POSTGRES_URL") or os.getenv("DATABASE_URL")
    if not uri:
        raise RuntimeError(
            "Missing POSTGRES_URL or DATABASE_URL for PostgreSQL checkpointer."
        )
    return uri


_runtime = PersistentAgentRuntime(_get_db_uri())


def init_checkpointer() -> None:
    _runtime.startup()


def close_checkpointer() -> None:
    _runtime.shutdown()


def _format_graph_result(snapshot_or_state: dict[str, Any]) -> dict[str, Any]:
    interrupts = snapshot_or_state.get("__interrupt__")
    if interrupts:
        first_interrupt = interrupts[0]
        raw_val = getattr(first_interrupt, "value", first_interrupt)
        proposed = (
            raw_val.get("proposedAction")
            if isinstance(raw_val, dict)
            else snapshot_or_state.get("proposed_action")
        )
        return {
            "status": "awaiting_approval",
            "steps": snapshot_or_state.get("steps") or [],
            "proposedAction": proposed,
            "output": None,
            "error": None,
        }

    return {
        "status": "completed",
        "steps": snapshot_or_state.get("steps") or [],
        "proposedAction": None,
        "output": snapshot_or_state.get("result"),
        "error": None,
    }


def invoke_agent_run(
    run_id: str,
    thread_id: str,
    user_id: str,
    prompt: str,
    context: dict[str, Any] | None = None,
) -> dict[str, Any]:
    config = {"configurable": {"thread_id": thread_id}}
    state_out = _runtime.graph.invoke(
        {
            "run_id": run_id,
            "user_id": user_id,
            "prompt": prompt,
            "context": context or {},
            "steps": [],
        },
        config=config,
    )
    return _format_graph_result(state_out)


def resume_agent_run(
    thread_id: str,
    approved: bool,
    payload: dict[str, Any] | None = None,
    note: str | None = None,
) -> dict[str, Any]:
    config = {"configurable": {"thread_id": thread_id}}
    state_out = _runtime.graph.invoke(
        Command(
            resume={
                "approved": approved,
                "note": note,
                "payload": payload or {},
            }
        ),
        config=config,
    )
    return _format_graph_result(state_out)