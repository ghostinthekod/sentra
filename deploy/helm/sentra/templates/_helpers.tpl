{{/* Labels every object of the release carries. */}}
{{- define "sentra.labels" -}}
app.kubernetes.io/part-of: sentra
app.kubernetes.io/managed-by: {{ .Release.Service }}
{{- end }}

{{/* Kafka's address: the chart's own broker, or the managed one named in values. */}}
{{- define "sentra.kafkaBootstrap" -}}
{{- if .Values.kafka.enabled -}}
sentra-kafka.{{ .Release.Namespace }}.svc:9092
{{- else -}}
{{ required "connections.kafka names the Kafka broker when kafka.enabled is false" .Values.connections.kafka }}
{{- end -}}
{{- end }}
