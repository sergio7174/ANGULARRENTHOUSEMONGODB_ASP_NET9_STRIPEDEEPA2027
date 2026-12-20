# agent-py/app/schemas.py
from __future__ import annotations
from typing import Any, Literal
from pydantic import BaseModel, Field


class AgentStepTraceOut(BaseModel):
    stepIndex: int
    nodeOrAgent: str
    toolName: str | None = None
    summary: str


class ProposedActionOut(BaseModel):
    toolName: str
    actionSummary: str
    payload: dict[str, Any] = Field(default_factory=dict)


class AgentInvokeRequest(BaseModel):
    runId: str
    threadId: str
    userId: str
    prompt: str
    context: dict[str, Any] | None = None


class AgentResumeRequest(BaseModel):
    runId: str
    threadId: str
    userId: str
    approvalId: str
    approved: bool
    payload: dict[str, Any] = Field(default_factory=dict)
    note: str | None = None


class AgentInvokeResponse(BaseModel):
    status: Literal["completed", "awaiting_approval", "failed"]
    steps: list[AgentStepTraceOut] = Field(default_factory=list)
    proposedAction: ProposedActionOut | None = None
    output: dict[str, Any] | str | None = None
    error: str | None = None


AgentStepTraceOut.model_rebuild()
ProposedActionOut.model_rebuild()
AgentInvokeRequest.model_rebuild()
AgentResumeRequest.model_rebuild()
AgentInvokeResponse.model_rebuild()